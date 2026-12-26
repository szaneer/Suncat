/**
 * @file SuncatPair.qml
 * @brief Display a transient client PIN only while its real Moonlight pairing request is live.
 */
import QtQuick 2.15
import QtQuick.Controls 2.15
import QtQuick.Layouts 1.15

NavigableDialog {
    id: sheet
    property string pin: ""
    property string computer: ""
    property string endpoint: ""
    width: Math.min(460, window.width - 48)
    padding: 28
    closePolicy: Popup.CloseOnEscape
    background: Rectangle { radius: 22; color: "#172029"; border.color: "#35424d" }
    contentItem: ColumnLayout {
        spacing: 14
        Image { source: "qrc:/res/mark.png"; Layout.preferredWidth: 48; Layout.preferredHeight: 48; Layout.alignment: Qt.AlignHCenter }
        Label {
            text: qsTr("Pair with %1").arg(sheet.computer)
            font.pixelSize: 23
            font.weight: Font.DemiBold
            color: "#f5f9fc"
            textFormat: Text.PlainText
            elide: Text.ElideRight
            Layout.fillWidth: true
            horizontalAlignment: Text.AlignHCenter
        }
        Label {
            text: sheet.endpoint
            font.pixelSize: 14
            color: "#afbfca"
            textFormat: Text.PlainText
            Layout.alignment: Qt.AlignHCenter
        }
        Rectangle {
            Layout.fillWidth: true
            implicitHeight: 92
            color: "#102b29"
            radius: 15
            Label {
                anchors.centerIn: parent
                text: sheet.visible ? sheet.pin : ""
                color: "#87f6d0"
                textFormat: Text.PlainText
                font.pixelSize: 49
                font.letterSpacing: 8
                font.weight: Font.DemiBold
            }
        }
        Label {
            text: qsTr("On the gaming PC, open Suncat and choose Pair device. Check for Suncat-Mac and enter this code.")
            font.pixelSize: 15
            color: "#d5e0e9"
            Layout.fillWidth: true
            wrapMode: Text.Wrap
            horizontalAlignment: Text.AlignHCenter
            lineHeight: 1.25
        }
        SuncatButton {
            id: hide
            text: qsTr("Hide code")
            Layout.alignment: Qt.AlignHCenter
            onClicked: sheet.close()
        }
    }
    onOpened: hide.forceActiveFocus(Qt.TabFocusReason)
}
