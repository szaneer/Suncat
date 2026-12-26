/**
 * @file suncatkeychain.cpp
 * @brief Store a single local-only item in the macOS login Keychain via Security.framework.
 */
#include "suncatkeychain.h"

#include <CoreFoundation/CoreFoundation.h>
#include <Security/Security.h>
#include <stdexcept>

namespace {
    /** @brief Scope queries to Suncat's private identity. No access groups or cloud sync. */
    CFMutableDictionaryRef query()
    {
        auto values = CFDictionaryCreateMutable(kCFAllocatorDefault, 0,
                                                &kCFTypeDictionaryKeyCallBacks, &kCFTypeDictionaryValueCallBacks);
        if (!values) {
            throw std::bad_alloc();
        }
        CFDictionarySetValue(values, kSecClass, kSecClassGenericPassword);
        CFDictionarySetValue(values, kSecAttrService, CFSTR("io.github.szaneer.Suncat.pairing.v1"));
        CFDictionarySetValue(values, kSecAttrAccount, CFSTR("Moonlight identity"));
        return values;
    }
}

bool SuncatKeychain::read(QByteArray &certificate, QByteArray &key)
{
    auto request = query();
    CFDictionarySetValue(request, kSecReturnData, kCFBooleanTrue);
    CFDictionarySetValue(request, kSecMatchLimit, kSecMatchLimitOne);
    CFTypeRef value = nullptr;
    const auto status = SecItemCopyMatching(request, &value);
    CFRelease(request);
    if (status == errSecItemNotFound) {
        return false;
    }
    if (status != errSecSuccess || !value || CFGetTypeID(value) != CFDataGetTypeID()) {
        if (value) {
            CFRelease(value);
        }
        throw std::runtime_error("Unlock your login Keychain and allow Suncat to read its pairing identity, then reopen Suncat.");
    }
    const auto data = static_cast<CFDataRef>(value);
    const auto length = CFDataGetLength(data);
    QByteArray item;
    if (length > 0 && length <= 32768) {
        item = QByteArray(reinterpret_cast<const char *>(CFDataGetBytePtr(data)), length);
    }
    CFRelease(value);
    const auto delimiter = item.indexOf('\0');
    if (delimiter <= 0 || delimiter >= item.size() - 1 || item.lastIndexOf('\0') != delimiter) {
        throw std::runtime_error("The saved Suncat pairing identity is unreadable. Its Keychain item was left unchanged.");
    }
    certificate = item.left(delimiter);
    key = item.mid(delimiter + 1);
    return true;
}

void SuncatKeychain::add(const QByteArray &certificate, const QByteArray &key)
{
    const QByteArray item = certificate + '\0' + key;
    auto request = query();
    auto data = CFDataCreate(kCFAllocatorDefault, reinterpret_cast<const UInt8 *>(item.constData()), item.size());
    if (!data) {
        CFRelease(request);
        throw std::bad_alloc();
    }
    CFDictionarySetValue(request, kSecAttrLabel, CFSTR("Suncat pairing identity"));
    CFDictionarySetValue(request, kSecValueData, data);
    const auto status = SecItemAdd(request, nullptr);
    CFRelease(data);
    CFRelease(request);
    if (status != errSecSuccess) {
        throw std::runtime_error("Suncat could not save its pairing identity in Keychain. Close other Suncat windows and reopen the app.");
    }
}
