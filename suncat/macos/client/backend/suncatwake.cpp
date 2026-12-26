/**
 * @file suncatwake.cpp
 * @brief Send a Wake-on-LAN packet without saving MAC addresses, changing routes or installing a listener.
 */
#include "suncatwake.h"

#include <QFileInfo>
#include <QHostAddress>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QNetworkProxy>
#include <QNetworkReply>
#include <QRegularExpression>
#include <QSet>
#include <QUdpSocket>

namespace {
    constexpr qint64 MaxStatus = 4 * 1024 * 1024; ///< Do not retain a large status document.
    constexpr qint64 MaxResponse = 16384; ///< Allow only a small JSON reply.
    constexpr int Timeout = 8000; ///< Absolute deadline per operation in milliseconds.

    /** @brief Only a literal peer-advertised Tailscale IPv4 endpoint is usable. */
    QUrl endpoint(const QJsonObject& peer)
    {
        static const QRegularExpression address(QStringLiteral(R"(^http://(100\.[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}):([1-9][0-9]{0,4})/?\z)"));
        const auto ips = peer.value("TailscaleIPs").toArray();
        for (const auto value : peer.value("PeerAPIURL").toArray()) {
            const auto url = value.toString();
            if (url.size() > 40) continue;
            const auto match = address.match(url);
            if (!match.hasMatch() || !ips.contains(match.captured(1)) || match.captured(2).toInt() > 65535) continue;
            QHostAddress ip(match.captured(1));
            if (ip.toString() != match.captured(1) || !ip.isInSubnet(QHostAddress("100.64.0.0"), 10)) continue;
            return QUrl(QStringLiteral("http://%1:%2/v0/wol").arg(ip.toString(), match.captured(2)), QUrl::StrictMode);
        }
        return {};
    }

    /** @brief Ignore tagged, shared or expired nodes. Tailscale enforces the actual permission on the peer. */
    bool personal(const QJsonObject& node)
    {
        const auto tags = node.value("Tags");
        return (tags.isUndefined() || tags.isNull() || (tags.isArray() && tags.toArray().isEmpty())) &&
            !node.value("ShareeNode").toBool() && !node.value("Expired").toBool();
    }
}

QByteArray WakePacket::mac(const QString& text)
{
    static const QRegularExpression format(QStringLiteral(R"(^(?:[0-9A-Fa-f]{12}|[0-9A-Fa-f]{2}([:-])(?:[0-9A-Fa-f]{2}\1){4}[0-9A-Fa-f]{2})\z)"));
    if (text.size() > 17 || !format.match(text).hasMatch()) return {};
    const auto bytes = QByteArray::fromHex(text.toLatin1());
    if (bytes.size() != 6 || (bytes.at(0) & 1) || bytes == QByteArray(6, '\0')) return {};
    return bytes.toHex(':');
}

QByteArray WakePacket::local(const QString& text)
{
    const auto address = mac(text);
    if (address.isEmpty()) return {};
    return QByteArray(6, char(0xff)) + QByteArray::fromHex(address).repeated(16);
}

QList<WakePeer> WakePacket::available(const QByteArray& status)
{
    if (status.size() > MaxStatus) return {};
    const auto data = QJsonDocument::fromJson(status).object();
    const auto self = data.value("Self").toObject();
    const auto owner = self.value("UserID").toInteger();
    const auto ownId = self.value("ID").toString();
    const auto ownIps = self.value("TailscaleIPs").toArray();
    if (data.value("BackendState").toString() != "Running" || owner <= 0 || !personal(self) ||
            ownId.isEmpty() || ownIps.isEmpty()) return {};
    const auto peers = data.value("Peer").toObject();
    QList<WakePeer> candidates;
    QSet<QString> addresses, ids;
    for (const auto entry : peers) {
        const auto peer = entry.toObject();
        const auto id = peer.value("ID").toString();
        if (!personal(peer) || !peer.value("Online").toBool() || peer.value("UserID").toInteger() != owner ||
                id.isEmpty() || id.size() > 128 || id == ownId) continue;
        const auto url = endpoint(peer);
        if (url.isEmpty() || ownIps.contains(url.host())) continue;
        if (ids.contains(id) || addresses.contains(url.host())) return {};
        ids.insert(id);
        addresses.insert(url.host());
        auto name = peer.value("HostName").toString().left(48);
        name.remove(QRegularExpression(QStringLiteral("[^A-Za-z0-9._ -]")));
        name = name.simplified();
        candidates.append({id, name.isEmpty() ? url.host() : name + "  ·  " + url.host(), url});
    }
    return candidates;
}

bool WakePacket::stillSelected(const WakePeer& selected, const QList<WakePeer>& current)
{
    int matches = 0;
    for (const auto& option : current) {
        if (option.id == selected.id && option.endpoint == selected.endpoint && option.label == selected.label) ++matches;
    }
    return !selected.id.isEmpty() && !selected.endpoint.isEmpty() && matches == 1;
}

bool WakePacket::accepted(int code, const QByteArray& response)
{
    if (code != 200 || response.size() > MaxResponse) return false;
    const auto sent = QJsonDocument::fromJson(response).object().value("SentTo").toArray();
    for (const auto target : sent) {
        if (target.isString() && !target.toString().trimmed().isEmpty()) return true;
    }
    return false;
}

SuncatWake::SuncatWake(QObject* parent) : QObject(parent) {}

QStringList SuncatWake::peers() const
{
    QStringList labels;
    for (const auto& peer : m_Peers) labels.append(peer.label);
    return labels;
}

bool SuncatWake::valid(const QString& value) const
{
    return !WakePacket::mac(value).isEmpty();
}

void SuncatWake::clear()
{
    if (m_Busy) return;
    m_Peers.clear();
    finished({}, false);
}

void SuncatWake::finished(const QString& text, bool failed)
{
    m_Busy = false;
    m_Address.clear();
    m_Selected = {};
    m_Message = text;
    m_Failed = failed;
    emit changed();
}

void SuncatWake::refresh()
{
    if (m_Busy) return;
    m_Peers.clear();
    status();
}

void SuncatWake::sendLocal(const QString& text)
{
    if (m_Busy) return;
    const auto packet = WakePacket::local(text);
    if (packet.isEmpty()) return finished(tr("Enter the gaming PC’s Ethernet MAC address."));
    QUdpSocket socket;
    if (socket.writeDatagram(packet, QHostAddress::Broadcast, 9) != packet.size()) {
        return finished(tr("Couldn’t send. Check Local Network access for Suncat."));
    }
    finished(tr("Packet sent on the local network. Check whether the PC comes online."), false);
}

void SuncatWake::sendRemote(int index, const QString& text)
{
    if (m_Busy) return;
    if (index < 0 || index >= m_Peers.size()) return finished(tr("Choose an online sender first."));
    m_Address = WakePacket::mac(text);
    if (m_Address.isEmpty()) return finished(tr("Enter the gaming PC’s Ethernet MAC address."));
    m_Selected = m_Peers.at(index);
    status();
}

void SuncatWake::status()
{
    // Never read PATH, shell input, a URL from the form or a user-supplied executable name.
    const QStringList tools {"/Applications/Tailscale.app/Contents/MacOS/Tailscale",
                             "/opt/homebrew/bin/tailscale", "/usr/local/bin/tailscale"};
    QString cli;
    for (const auto& path : tools) {
        const QFileInfo tool(path);
        if (tool.isFile() && tool.isExecutable()) { cli = path; break; }
    }
    if (cli.isEmpty()) return finished(tr("Open Tailscale and install its command line tool on this Mac."));
    m_Busy = true;
    m_Failed = false;
    m_Message = tr("Checking Tailscale on this Mac…");
    emit changed();
    auto process = new QProcess(this);
    process->setStandardInputFile(QProcess::nullDevice());
    process->setStandardErrorFile(QProcess::nullDevice());
    connect(process, &QProcess::errorOccurred, this, [this, process](QProcess::ProcessError issue) {
        if (issue == QProcess::FailedToStart) {
            process->deleteLater();
            finished(tr("Couldn’t start the local Tailscale command."));
        }
    });
    connect(process, &QProcess::readyReadStandardOutput, process, [process]() {
        if (process->bytesAvailable() > MaxStatus) process->kill();
    });
    QTimer::singleShot(Timeout, process, [process]() {
        if (process->state() != QProcess::NotRunning) process->kill();
    });
    connect(process, &QProcess::finished, this, [this, process](int code, QProcess::ExitStatus result) {
        process->deleteLater();
        if (code || result != QProcess::NormalExit || process->bytesAvailable() > MaxStatus)
            return finished(tr("Tailscale did not respond. Check that it’s connected, then try again."));
        const auto current = WakePacket::available(process->readAllStandardOutput());
        if (m_Address.isEmpty()) {
            m_Peers = current;
            if (current.isEmpty()) return finished(tr("No eligible sender. Use another awake computer on your home LAN signed in to the same Tailscale account."));
            return finished(tr("Choose the computer that stays awake on the PC’s home network."), false);
        }
        if (!WakePacket::stillSelected(m_Selected, current)) {
            m_Peers.clear();
            return finished(tr("The sender changed or went offline. Refresh and choose again."));
        }
        request();
    });
    process->start(cli, {"status", "--json"}, QIODevice::ReadOnly);
}

void SuncatWake::request()
{
    if (!m_Network) {
        m_Network = new QNetworkAccessManager(this);
        m_Network->setProxy(QNetworkProxy::NoProxy);
    }
    m_Message = tr("Sending a wake request through Tailscale…");
    emit changed();
    QNetworkRequest request(m_Selected.endpoint);
    request.setHeader(QNetworkRequest::ContentTypeHeader, "application/x-www-form-urlencoded");
    request.setAttribute(QNetworkRequest::RedirectPolicyAttribute, QNetworkRequest::ManualRedirectPolicy);
    request.setAttribute(QNetworkRequest::CookieLoadControlAttribute, QNetworkRequest::Manual);
    request.setAttribute(QNetworkRequest::CookieSaveControlAttribute, QNetworkRequest::Manual);
    request.setAttribute(QNetworkRequest::AuthenticationReuseAttribute, QNetworkRequest::Manual);
    request.setAttribute(QNetworkRequest::CacheSaveControlAttribute, false);
    auto reply = m_Network->post(request, "mac=" + m_Address.toPercentEncoding());
    reply->setReadBufferSize(MaxResponse+1);
    connect(reply, &QNetworkReply::readyRead, reply, [reply]() {
        if (reply->bytesAvailable() > MaxResponse) reply->abort();
    });
    QTimer::singleShot(Timeout, reply, [reply]() {
        if (reply->isRunning()) reply->abort();
    });
    connect(reply, &QNetworkReply::finished, this, [this, reply]() {
        const auto code = reply->attribute(QNetworkRequest::HttpStatusCodeAttribute).toInt();
        reply->deleteLater();
        if (code == 403) return finished(tr("Tailscale denied this request. Check the sender’s wake permissions."));
        if (reply->error() != QNetworkReply::NoError || !WakePacket::accepted(code, reply->readAll()))
            return finished(tr("The sender didn’t confirm a packet. Check its connection and Tailscale version."));
        finished(tr("The sender sent a wake packet. Wait for the PC to come online before connecting."), false);
    });
}
