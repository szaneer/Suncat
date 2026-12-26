/**
 * @file SuncatWakeSheet.qml
 * @brief One explicit wake action. Keep the Ethernet address and sender private to this sheet.
 */
import QtQuick 2.15
import QtQuick.Controls 2.15
import QtQuick.Layouts 1.15
import SuncatWake 1.0

NavigableDialog {
    id: sheet
    width: Math.min(540, window.width - 42)
    padding: 25
    property bool remote: false
    closePolicy: service.busy ? Popup.NoAutoClose : Popup.CloseOnEscape
    onOpened: address.forceActiveFocus(Qt.TabFocusReason)
    onClosed: {
        address.clear()
        sender.currentIndex = -1
        service.clear()
        remote = false
    }
    SuncatWake { id: service }
    contentItem: ColumnLayout {
        spacing: 13
        Label {
            text: qsTr("Wake your PC")
            color: "#f5f9fc"
            font.pixelSize: 24
            font.weight: Font.DemiBold
        }
        RowLayout {
            Layout.fillWidth: true
            spacing: 9
            SuncatButton {
                text: qsTr("At home")
                enabled: !service.busy
                selected: !sheet.remote
                Layout.fillWidth: true
                Layout.preferredWidth: 180
                Accessible.checkable: true
                Accessible.checked: selected
                onClicked: if (sheet.remote) { sheet.remote = false; service.clear() }
            }
            SuncatButton {
                text: qsTr("Over Tailscale")
                enabled: !service.busy
                selected: sheet.remote
                Layout.fillWidth: true
                Layout.preferredWidth: 180
                Accessible.checkable: true
                Accessible.checked: selected
                onClicked: if (!sheet.remote) {
                    sheet.remote = true
                    service.refresh()
                }
            }
        }
        Label {
            text: sheet.remote ? qsTr("An awake computer at home can send the wake packet. Choose a sender on the same network as the gaming PC.") :
                        qsTr("Send one wake packet from this Mac. Connect to the same home network as the gaming PC first.")
            wrapMode: Text.Wrap
            color: "#b8c9d4"
            font.pixelSize: 15
            lineHeight: 1.18
            Layout.fillWidth: true
        }
        Label {
            text: qsTr("Gaming PC’s Ethernet MAC address")
            font.weight: Font.DemiBold
            font.pixelSize: 15
            color: "#e8eff5"
        }
        TextField {
            id: address
            Layout.fillWidth: true
            Layout.preferredHeight: 47
            Accessible.name: qsTr("Gaming PC Ethernet MAC address")
            font.pixelSize: 16
            leftPadding: 15
            rightPadding: 15
            inputMethodHints: Qt.ImhNoPredictiveText | Qt.ImhNoAutoUppercase
            maximumLength: 64
            selectByMouse: true
            enabled: !service.busy
            background: Rectangle {
                color: "#10161d"
                border.color: address.activeFocus ? "#7af1cd" : "#364653"
                border.width: address.activeFocus ? 2 : 1
                radius: 11
            }
            Text {
                visible: !address.text.length && !address.preeditText.length
                anchors.left: parent.left
                anchors.leftMargin: 15
                anchors.verticalCenter: parent.verticalCenter
                color: "#98adba"
                font.pixelSize: 16
                text: "00:00:00:00:00:00"
                Accessible.ignored: true
            }
        }
        RowLayout {
            visible: sheet.remote
            Layout.fillWidth: true
            spacing: 9
            ComboBox {
                id: sender
                Accessible.name: qsTr("Wake sender")
                enabled: !service.busy && count > 0
                Layout.fillWidth: true
                Layout.minimumWidth: 176
                Layout.preferredWidth: 310
                model: service.peers
                displayText: currentIndex < 0 ? qsTr("Choose a sender") : currentText
                currentIndex: -1
                onModelChanged: currentIndex = -1
            }
            SuncatButton {
                text: qsTr("Refresh")
                compact: true
                enabled: !service.busy
                onClicked: { sender.currentIndex = -1; service.refresh() }
            }
        }
        Label {
            text: address.text.length > 0 && !service.valid(address.text) ? qsTr("Enter six pairs of hexadecimal digits from the physical Ethernet adapter.") :
                  service.message || qsTr("Wake on magic packet must be enabled. The address is forgotten when you close this window.")
            color: service.failed || (address.text.length && !service.valid(address.text)) ? "#ffcc8b" : "#aec2d0"
            wrapMode: Text.Wrap
            textFormat: Text.PlainText
            font.pixelSize: 14
            lineHeight: 1.18
            Layout.fillWidth: true
            Layout.minimumHeight: 61
        }
        RowLayout {
            Layout.fillWidth: true
            Item { Layout.fillWidth: true }
            SuncatButton {
                text: qsTr("Close")
                enabled: !service.busy
                onClicked: sheet.close()
            }
            SuncatButton {
                primary: true
                text: service.busy ? qsTr("Working…") : qsTr("Send wake packet")
                enabled: !service.busy && service.valid(address.text) && (!sheet.remote || sender.currentIndex >= 0)
                onClicked: {
                    if (sheet.remote) service.sendRemote(sender.currentIndex, address.text)
                    else service.sendLocal(address.text)
                }
            }
        }
    }
}
