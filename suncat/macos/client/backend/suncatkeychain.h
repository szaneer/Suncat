/**
 * @file suncatkeychain.h
 * @brief Keep a single, independent Moonlight client identity in the Mac's login Keychain.
 */
#pragma once

#include <QByteArray>

namespace SuncatKeychain {
    /**
     * @brief Read the certificate and private key as one item.
     * @param certificate Receives the existing PEM certificate.
     * @param key Receives the existing private PEM key.
     * @return False only when no identity has ever been saved. Throws on access or data errors.
     */
    bool read(QByteArray &certificate, QByteArray &key);

    /**
     * @brief Add a new local identity, never replacing a saved item or using a plaintext fallback.
     * @param certificate Generated public certificate.
     * @param key Generated private key.
     */
    void add(const QByteArray &certificate, const QByteArray &key);
}
