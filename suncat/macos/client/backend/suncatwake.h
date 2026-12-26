/**
 * @file suncatwake.h
 * @brief Opt-in Wake-on-LAN using a local broadcast or an explicit same-owner Tailscale peer.
 */
#pragma once

#include <QList>
#include <QNetworkAccessManager>
#include <QObject>
#include <QProcess>
#include <QStringList>
#include <QTimer>
#include <QUrl>

/** @brief Only the peer identity, display label and validated API origin survive a status read. */
struct WakePeer {
    QString id; ///< Tailscale stable node identifier.
    QString label; ///< Sanitized label with exact Tailscale IPv4.
    QUrl endpoint; ///< The peer's own canonical 100.64.0.0/10 address and advertised port.
};

namespace WakePacket {
    /** @brief Normalize one unicast Ethernet address or return empty on invalid input. */
    QByteArray mac(const QString& value);
    /** @brief Construct a single standard 102-byte magic packet. */
    QByteArray local(const QString& value);
    /** @brief Select only online, untagged peers belonging to the signed-in account. */
    QList<WakePeer> available(const QByteArray& status);
    /** @brief Require the same sender and address again immediately before dispatch. */
    bool stillSelected(const WakePeer& selected, const QList<WakePeer>& current);
    /** @brief Recognize an explicit success response, never exposing returned adapter names. */
    bool accepted(int code, const QByteArray& response);
}

/** @brief No access to Tailscale or network activity until a user requests a local or remote wake operation. */
class SuncatWake : public QObject {
    Q_OBJECT
    Q_PROPERTY(bool busy READ busy NOTIFY changed)
    Q_PROPERTY(QStringList peers READ peers NOTIFY changed)
    Q_PROPERTY(QString message READ message NOTIFY changed)
    Q_PROPERTY(bool failed READ failed NOTIFY changed)

public:
    explicit SuncatWake(QObject* parent = nullptr);
    bool busy() const { return m_Busy; }
    bool failed() const { return m_Failed; }
    QString message() const { return m_Message; }
    QStringList peers() const;
    Q_INVOKABLE bool valid(const QString& value) const;
    Q_INVOKABLE void refresh();
    Q_INVOKABLE void sendLocal(const QString& value);
    Q_INVOKABLE void sendRemote(int index, const QString& value);
    Q_INVOKABLE void clear();

signals:
    void changed();

private:
    void status();
    void finished(const QString& text, bool failed = true);
    void request();
    bool m_Busy = false; ///< Prevent overlapping sends and refreshes.
    bool m_Failed = false; ///< Distinguish errors from neutral guidance.
    QString m_Message; ///< Fixed local status only, no network or command text.
    QByteArray m_Address; ///< Temporary normalized MAC for the requested relay send.
    QList<WakePeer> m_Peers; ///< Discarded when the sheet closes.
    WakePeer m_Selected; ///< Immutable copy to revalidate before sending.
    QNetworkAccessManager* m_Network = nullptr; ///< Private, proxy-free access created on first remote send.
};
