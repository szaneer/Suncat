/**
 * @file SuncatButton.qml
 * @brief A keyboard and gamepad accessible action with visible hover, pressed and focus states.
 */
import QtQuick 2.15
import QtQuick.Controls 2.15

Button {
    id: action
    property bool primary: false
    property bool quiet: false
    property bool selected: false
    property int size: 14
    property bool compact: false
    focusPolicy: Qt.StrongFocus
    topInset: 0
    bottomInset: 0
    topPadding: 0
    bottomPadding: 0
    hoverEnabled: true
    leftPadding: compact ? 12 : 19
    rightPadding: leftPadding
    implicitHeight: compact ? 36 : 44
    implicitWidth: Math.max(40, contentItem.implicitWidth + leftPadding + rightPadding)
    Accessible.name: text
    Keys.onReturnPressed: clicked()
    Keys.onEnterPressed: clicked()
    contentItem: Text {
        text: action.text
        textFormat: Text.PlainText
        horizontalAlignment: Text.AlignHCenter
        verticalAlignment: Text.AlignVCenter
        elide: Text.ElideRight
        font.pixelSize: action.size
        font.weight: Font.DemiBold
        color: !action.enabled ? "#9aaab5" : action.primary ? "#0b332c" :
               action.selected ? "#83f5d2" : "#e6ecf2"
    }
    background: Rectangle {
        radius: action.compact ? 10 : 13
        color: !action.enabled ? "#26323d" :
               action.primary ? (action.down ? "#50ccaa" : action.hovered ? "#a1ffe1" : "#7af1cd") :
               action.selected ? "#183d39" : action.down ? "#33434e" :
               action.hovered ? "#293641" : action.quiet ? "transparent" : "#222c36"
        border.color: action.visualFocus ? "#a4ffee" : action.selected ? "#59cdab" : "#34404a"
        border.width: action.visualFocus ? 2 : action.selected ? 1 : 0
        Behavior on color { ColorAnimation { duration: 100 } }
    }
}
