/**
 * @file test-wake.cpp
 * @brief Offline Qt tests for the Mac wake sheet. No CLI, interface access or real network sends.
 */
#include "suncatwake.h"

#include <QCoreApplication>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <cstdio>
#include <cstdlib>

namespace {
    int assertions = 0;

    /** @brief Remain effective in optimized release builds. */
    void require(bool ok)
    {
        if (!ok) {
            std::fprintf(stderr, "Wake assertion %d failed\n", assertions + 1);
            std::exit(1);
        }
        ++assertions;
    }
}

int main(int argc, char** argv)
{
    QCoreApplication app(argc, argv);
    const auto address = QStringLiteral("02:13:24:35:46:57");
    for (const auto& valid : {address, QString("02-13-24-35-46-57"), QString("021324354657")}) {
        const auto packet = WakePacket::local(valid);
        require(packet == QByteArray(6, char(0xff)) + QByteArray::fromHex("021324354657").repeated(16));
        require(WakePacket::mac(valid) == address.toLatin1());
    }
    for (const auto value : {"", "00:00:00:00:00:00", "ff:ff:ff:ff:ff:ff", "010000000000", "0213 24354657",
                             "02:13-24:35:46:57", "02:13:24:35:46:57\n", "02:13:24:35:46:57;", "00112233445566"}) {
        require(WakePacket::local(value).isEmpty());
    }

    const QJsonObject self {{"ID","node-client"},{"UserID",qint64(99999999999)},{"TailscaleIPs",QJsonArray{"100.67.1.2"}}};
    const QJsonObject relay {{"ID","node-home"},{"UserID",qint64(99999999999)},{"TailscaleIPs",QJsonArray{"100.67.1.3"}},
                             {"Online",true},{"HostName","<Home> \u202e##"},{"PeerAPIURL",QJsonArray{"http://100.67.1.3:41230/"}}};
    auto encode = [&](QJsonObject peer) {
        return QJsonDocument(QJsonObject{{"BackendState","Running"},{"Self",self},{"Peer",QJsonObject{{"one",peer}}}})
            .toJson(QJsonDocument::Compact);
    };
    const auto raw = encode(relay);
    const auto eligible = WakePacket::available(raw);
    require(eligible.size() == 1);
    const auto selected = eligible.at(0);
    require(selected.label == QStringLiteral("Home  ·  100.67.1.3"));
    require(selected.endpoint == QUrl("http://100.67.1.3:41230/v0/wol"));
    require(WakePacket::stillSelected(selected, eligible));
    require(!WakePacket::stillSelected(selected, {}));
    require(!WakePacket::stillSelected(selected, {selected,selected}));
    for (const auto value : {"http://100.67.1.3:33/foo", "http://100.67.1.3:33?foo", "http://100.67.1.3:33#",
                             "http://100.67.1.3:0", "http://100.67.1.3:65536", "http://100.67.1.3:0123",
                             "http://100.67.1.4:44", "http://localhost:44", "https://100.67.1.3:44",
                             "http://user@100.67.1.3:44", "http://100.67.1.3:44\n", "file:///a"}) {
        auto sample = relay;
        sample["PeerAPIURL"] = QJsonArray{value};
        require(WakePacket::available(encode(sample)).isEmpty());
    }
    for (const auto ip : {"100.63.1.3","100.128.1.3","100.67.1.2","100.67.1.256","100.067.1.3",
                          "127.0.0.1","10.0.0.1","192.0.2.1","169.254.169.254"}) {
        auto sample = relay;
        sample["TailscaleIPs"] = QJsonArray{ip};
        sample["PeerAPIURL"] = QJsonArray{QString("http://%1:8800").arg(ip)};
        require(WakePacket::available(encode(sample)).isEmpty());
    }
    const QJsonObject changed {{"Online",false},{"UserID",1},{"ID","node-client"},{"ShareeNode",true},
                               {"Tags",QJsonArray{"tag:test"}},{"Expired",true}};
    for (const auto& key : changed.keys()) {
        auto sample = relay;
        sample[key] = changed.value(key);
        require(WakePacket::available(encode(sample)).isEmpty());
    }
    auto corrupt = raw;
    require(WakePacket::available(corrupt.replace("Running","Stopped")).isEmpty());
    require(WakePacket::available("{").isEmpty());
    require(WakePacket::available(QByteArray(4194305, ' ')).isEmpty());
    auto moved = raw;
    require(!WakePacket::stillSelected(selected, WakePacket::available(moved.replace("41230","41231"))));
    auto replaced = raw;
    require(!WakePacket::stillSelected(selected, WakePacket::available(replaced.replace("node-home","node-other"))));
    const auto reply = QByteArray(R"({"SentTo":["Ethernet"]})");
    require(WakePacket::accepted(200,reply));
    for (const auto code : {204,301,302,307,401,403,500}) require(!WakePacket::accepted(code,reply));
    for (const auto value : {"{}","{","[]",R"({"SentTo":[]})",R"({"SentTo":[0]})",R"({"SentTo":[""]})"}) {
        require(!WakePacket::accepted(200,value));
    }
    require(!WakePacket::accepted(200,reply+QByteArray(16384,' ')));
    SuncatWake api;
    require(api.peers().isEmpty() && !api.busy() && !api.failed());
    api.sendRemote(0, address);
    require(api.failed() && !api.busy());
    api.sendLocal("invalid");
    require(api.failed() && !api.busy());
    api.clear();
    require(api.message().isEmpty() && !api.failed());
    std::printf("%d offline Wake-on-LAN checks passed\n", assertions);
}
