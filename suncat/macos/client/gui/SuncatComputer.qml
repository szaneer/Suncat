/**
 * @file SuncatComputer.qml
 * @brief Host state and actual selected endpoint. The transport label never promises a direct route.
 */
import QtQuick 2.15
import QtQuick.Controls 2.15
import QtQuick.Layouts 1.15
import "Endpoint.js" as Endpoint

RowLayout {
    id: row
    property string label
    property string endpoint
    property bool online
    property bool paired
    property bool pending
    property bool checking
    property bool streaming
    signal options()
    readonly property var connection: Endpoint.parse(endpoint)
    readonly property string action: checking ? qsTr("Checking…") : !online ? qsTr("Offline") :
            pending ? qsTr("Show code") : !paired ? qsTr("Pair device") : qsTr("Open library")
    spacing: 16
    Rectangle {
        Layout.preferredWidth: 50
        Layout.preferredHeight: 50
        radius: 14
        color: row.online ? "#1a403b" : "#303d49"
        Rectangle {
            width: 26; height: 18; radius: 4
            anchors.centerIn: parent
            anchors.verticalCenterOffset: -2
            color: "transparent"
            border.width: 2
            border.color: row.online ? "#83f3d0" : "#bdc9d4"
            Rectangle {
                width: 14; height: 2; radius: 1
                anchors.top: parent.bottom
                anchors.topMargin: 3
                anchors.horizontalCenter: parent.horizontalCenter
                color: parent.border.color
            }
        }
    }
    ColumnLayout {
        Layout.fillWidth: true
        spacing: 5
        Label {
            text: row.label
            textFormat: Text.PlainText
            Layout.fillWidth: true
            elide: Text.ElideRight
            font.pixelSize: 18
            font.weight: Font.DemiBold
            color: "#f2f7fb"
        }
        Label {
            text: (row.connection.route ? row.connection.route + "   ·   " : "") + row.endpoint
            textFormat: Text.PlainText
            Layout.fillWidth: true
            elide: Text.ElideRight
            font.pixelSize: 14
            color: "#aebeca"
        }
    }
    Row {
        Layout.alignment: Qt.AlignVCenter
        visible: row.width >= 660 && row.online && !row.checking
        spacing: 8
        Rectangle { width: 7; height: 7; radius: 4; color: "#83f3d0"; anchors.verticalCenter: parent.verticalCenter }
        Label {
            text: row.streaming ? qsTr("In session") : row.paired ? qsTr("Ready") : qsTr("Online")
            font.pixelSize: 14
            color: "#c4dedb"
        }
    }
    Rectangle {
        Layout.preferredWidth: 135
        Layout.preferredHeight: 40
        color: row.online && !row.checking ? "#7af1cd" : "#2c3947"
        radius: 11
        Label {
            anchors.centerIn: parent
            text: row.action
            font.pixelSize: 14
            font.weight: Font.DemiBold
            color: row.online && !row.checking ? "#0d322a" : "#cbd9e3"
        }
    }
    SuncatButton {
        text: "•••"
        Accessible.name: qsTr("Computer options")
        compact: true
        quiet: true
        onClicked: row.options()
    }
}
