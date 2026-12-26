/**
 * @file SuncatHome.qml
 * @brief First connection and saved-computer header shared by the keyboard, mouse and controller.
 */
import QtQuick 2.15
import QtQuick.Controls 2.15
import QtQuick.Layouts 1.15
import StreamingPreferences 1.0

Item {
    id: home
    property bool empty: true
    property bool busy: false
    property string failure: ""
    property bool pending: false
    property string result: ""
    signal connectRequested(string target)
    signal showPair()
    signal add()
    readonly property real area: Math.min(width - 88, 920)
    readonly property real savedArtHeight: Math.min(Math.round(width * 0.252), 308)
    height: empty ? Math.max(480, Math.min(pcGrid.height, 730)) : savedArtHeight + 75

    /** @brief Keep the same path for the toolbar shortcut and the primary action. */
    function focusForm() { form.editAddress() }

    Item {
        id: art
        width: home.width
        height: home.empty ? Math.min(home.height - 197, Math.round(width * 0.347), 408) :
                             home.savedArtHeight
        clip: true
        Image {
            source: "qrc:/res/banner.png"
            anchors.fill: parent
            fillMode: Image.PreserveAspectCrop
            verticalAlignment: Image.AlignVCenter
            horizontalAlignment: Image.AlignRight
            mipmap: true
        }
        Rectangle {
            anchors.left: parent.left
            anchors.right: parent.right
            anchors.bottom: parent.bottom
            height: parent.height * 0.24
            gradient: Gradient {
                GradientStop { position: 0; color: "#0010161d" }
                GradientStop { position: 1; color: "#10161d" }
            }
        }
        Column {
            anchors.verticalCenter: parent.verticalCenter
            anchors.left: parent.left
            anchors.leftMargin: (home.width - home.area) / 2
            width: Math.min(home.area * 0.51, 450)
            spacing: 13
            Label {
                width: parent.width
                text: home.empty ? qsTr("Connect your PC") : qsTr("Your computers")
                color: "#f6fafb"
                font.pixelSize: Math.min(43, Math.round(home.width / 25))
                font.weight: Font.Bold
                wrapMode: Text.WordWrap
            }
            Label {
                width: Math.min(parent.width, 375)
                text: home.empty ? qsTr("On the gaming PC, open Suncat and choose Pair device to find its address.") :
                      home.pending ? qsTr("Finish pairing on your gaming PC.") :
                      home.result || qsTr("Choose a PC to see your games or resume a session.")
                color: "#c3d3da"
                textFormat: Text.PlainText
                font.pixelSize: 16
                wrapMode: Text.WordWrap
                lineHeight: 1.24
            }
            SuncatButton {
                visible: home.pending
                text: qsTr("Show pairing code")
                onClicked: home.showPair()
            }
        }
    }
    SuncatConnect {
        id: form
        visible: home.empty
        anchors.top: art.bottom
        anchors.topMargin: 26
        anchors.horizontalCenter: parent.horizontalCenter
        width: Math.min(640, home.width - 108)
        busy: home.busy
        failure: home.failure
        onConnectRequested: function(target) { home.connectRequested(target) }
    }
    RowLayout {
        visible: !home.empty
        anchors.top: art.bottom
        anchors.horizontalCenter: parent.horizontalCenter
        width: home.area
        height: 67
        Label {
            text: qsTr("Saved PCs")
            color: "#edf3f9"
            font.pixelSize: 19
            font.weight: Font.DemiBold
            Layout.fillWidth: true
        }
        SuncatButton {
            text: qsTr("+  Add PC")
            enabled: !home.busy && !home.pending
            compact: true
            onClicked: home.add()
        }
    }
}
