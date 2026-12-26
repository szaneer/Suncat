/**
 * @file SuncatConnect.qml
 * @brief Private network connection form. The exact stream port is visible before connecting.
 */
import QtQuick 2.15
import QtQuick.Controls 2.15
import QtQuick.Layouts 1.15
import "Endpoint.js" as Endpoint

ColumnLayout {
    id: form
    property bool busy: false
    property string failure: ""
    property bool edited: false
    property bool submitted: false
    readonly property var endpoint: Endpoint.parse(address.text)
    readonly property bool valid: !!endpoint.target
    readonly property string warning: (!edited && failure) ||
        ((!address.activeFocus || submitted || !Endpoint.incomplete(address.text)) ? endpoint.error : "")
    signal connectRequested(string target)
    spacing: 12

    /** @brief Clear the previous target when opening a new dialog. */
    function reset() {
        edited = false
        submitted = false
        address.clear()
        address.forceActiveFocus()
    }
    /** @brief Focus the address field from the New shortcut or after a failed attempt. */
    function editAddress() { address.forceActiveFocus() }

    Label {
        text: qsTr("Gaming PC address")
        font.pixelSize: 16
        font.weight: Font.DemiBold
        color: "#f3f7fa"
    }
    RowLayout {
        spacing: 12
        Layout.fillWidth: true
        TextField {
            id: address
            objectName: "privateAddress"
            Accessible.name: qsTr("Gaming PC address")
            Layout.preferredHeight: 48
            Layout.fillWidth: true
            Layout.minimumWidth: 170
            color: "#f6faff"
            font.pixelSize: 16
            leftPadding: 16
            rightPadding: suffix.visible ? suffix.width + 26 : 16
            enabled: !form.busy
            selectByMouse: true
            maximumLength: 96
            inputMethodHints: Qt.ImhNoPredictiveText | Qt.ImhNoAutoUppercase
            onTextEdited: { form.edited = true; form.submitted = false }
            onAccepted: {
                form.submitted = true
                if (form.valid && !form.busy) form.connectRequested(form.endpoint.target)
            }
            background: Rectangle {
                radius: 13
                color: "#1b2530"
                border.color: address.activeFocus ? "#7af1cd" : "#35434f"
                border.width: address.activeFocus ? 2 : 1
            }
            Text {
                visible: !address.text.length && !address.preeditText.length
                anchors.left: parent.left
                anchors.leftMargin: 16
                anchors.right: suffix.left
                anchors.rightMargin: 12
                anchors.verticalCenter: parent.verticalCenter
                text: qsTr("Enter a private IPv4 address")
                font.pixelSize: 16
                color: "#96a7b6"
                elide: Text.ElideRight
                Accessible.ignored: true
            }
            Text {
                id: suffix
                visible: address.text.indexOf(":") < 0
                anchors.right: parent.right
                anchors.rightMargin: 16
                anchors.verticalCenter: parent.verticalCenter
                text: ":48189"
                font.pixelSize: 15
                color: "#9fb5c3"
            }
        }
        SuncatButton {
            objectName: "connectButton"
            text: form.busy ? qsTr("Checking…") : qsTr("Connect")
            primary: true
            enabled: form.valid && !form.busy
            Layout.preferredHeight: 48
            Layout.preferredWidth: 124
            onClicked: if (form.valid && !form.busy) form.connectRequested(form.endpoint.target)
        }
    }
    Label {
        Layout.fillWidth: true
        Layout.minimumHeight: 43
        textFormat: Text.PlainText
        wrapMode: Text.Wrap
        text: form.warning || (form.busy ? qsTr("Looking for the streaming host…") :
              form.valid ? (form.endpoint.route + "   ·   " + (form.endpoint.port === "48189" ? "Suncat" : "Sunshine") + "   ·   " + form.endpoint.target) :
              qsTr("Away from home? Use the gaming PC’s own Tailscale address."))
        color: form.warning ? "#ffcc8a" : form.valid ? "#8deccc" : "#aabac7"
        font.pixelSize: 14
        lineHeight: 1.2
    }
    onBusyChanged: if (busy) edited = false
}
