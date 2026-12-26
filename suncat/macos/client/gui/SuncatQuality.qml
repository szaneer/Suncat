/**
 * @file SuncatQuality.qml
 * @brief Review and explicitly save a client-side stream profile. Never renegotiate a running stream.
 */
import QtQuick 2.15
import QtQuick.Controls 2.15
import QtQuick.Layouts 1.15
import QtQuick.Window 2.15
import SystemProperties 1.0
import StreamingPreferences 1.0

NavigableDialog {
    id: sheet
    width: Math.min(540, window.width - 40)
    padding: 24
    property int selectedIndex: -1
    readonly property var modes: [
        {width: 1920, height: 1080, fps: 60, mbps: 18, title: "1080p", detail: qsTr("Remote play")},
        {width: 2560, height: 1440, fps: 60, mbps: 24, title: "1440p", detail: qsTr("More detail")},
        {width: 3840, height: 2160, fps: 60, mbps: 32, title: "4K", detail: qsTr("Large display")},
        {width: 1920, height: 1080, fps: 120, mbps: 28, title: "1080p", detail: qsTr("Fast motion")}
    ]
    readonly property var choice: selectedIndex >= 0 ? modes[selectedIndex] : null
    property bool lowDelay: true
    property bool hdrEnabled: false
    property bool statsEnabled: false
    background: Rectangle { radius: 20; color: "#172029"; border.color: "#36434d" }

    onOpened: {
        selectedIndex = -1
        for (var i = 0; i < modes.length; ++i) {
            if (StreamingPreferences.width === modes[i].width && StreamingPreferences.height === modes[i].height &&
                StreamingPreferences.fps === modes[i].fps) selectedIndex = i
        }
        lowDelay = !StreamingPreferences.enableVsync && !StreamingPreferences.framePacing
        hdrEnabled = StreamingPreferences.enableHdr && SystemProperties.supportsHdr
        statsEnabled = StreamingPreferences.showPerformanceOverlay
        modesRepeater.itemAt(Math.max(selectedIndex, 0)).forceActiveFocus(Qt.TabFocusReason)
    }

    /** @brief Apply only the reviewed quality, codec and pacing options to the next session. */
    function save() {
        if (!choice) return
        StreamingPreferences.width = choice.width
        StreamingPreferences.height = choice.height
        StreamingPreferences.fps = choice.fps
        StreamingPreferences.bitrateKbps = Math.round(rate.value) * 1000
        StreamingPreferences.autoAdjustBitrate = false
        StreamingPreferences.videoCodecConfig = StreamingPreferences.VCC_FORCE_HEVC
        StreamingPreferences.videoDecoderSelection = StreamingPreferences.VDS_AUTO
        StreamingPreferences.enableYUV444 = false
        StreamingPreferences.enableVsync = !lowDelay
        StreamingPreferences.framePacing = !lowDelay
        StreamingPreferences.enableHdr = hdrEnabled && SystemProperties.supportsHdr
        StreamingPreferences.showPerformanceOverlay = statsEnabled
        StreamingPreferences.save()
        accept()
    }

    onAboutToShow: rate.value = Math.max(5, Math.min(100, Math.round(StreamingPreferences.bitrateKbps / 1000)))
    contentItem: ColumnLayout {
        spacing: 12
        Label {
            text: qsTr("Stream quality")
            font.pixelSize: 24
            font.weight: Font.DemiBold
            color: "#f5f9fc"
        }
        Label {
            text: qsTr("Applies to your next stream. HEVC with automatic decoding.")
            color: "#afbfca"
            Layout.fillWidth: true
            wrapMode: Text.WordWrap
            font.pixelSize: 14
        }
        GridLayout {
            Layout.fillWidth: true
            columns: 2
            columnSpacing: 9
            rowSpacing: 9
            Repeater {
                id: modesRepeater
                model: sheet.modes
                SuncatButton {
                    objectName: "profile" + index
                    selected: sheet.selectedIndex === index
                    text: modelData.title + "   ·   " + modelData.fps + " fps"
                    Layout.fillWidth: true
                    Layout.preferredWidth: 200
                    Layout.preferredHeight: 63
                    topPadding: Math.max(0, (height - contentItem.implicitHeight) / 2)
                    bottomPadding: topPadding
                    Accessible.checkable: true
                    Accessible.checked: selected
                    Accessible.name: modelData.detail + " " + text
                    contentItem: Column {
                        spacing: 4
                        Label {
                            text: modelData.title + "   ·   " + modelData.fps + " fps"
                            font.weight: Font.DemiBold
                            font.pixelSize: 16
                            color: sheet.selectedIndex === index ? "#89f3d1" : "#f3f7fa"
                        }
                        Label {
                            text: modelData.detail
                            font.pixelSize: 13
                            color: "#b0bfcb"
                        }
                    }
                    onClicked: {
                        sheet.selectedIndex = index
                        rate.value = modelData.mbps
                    }
                }
            }
        }
        RowLayout {
            Layout.fillWidth: true
            Label { text: qsTr("Video bitrate"); font.pixelSize: 14; color: "#e1ebf2" }
            Slider {
                id: rate
                Layout.fillWidth: true
                from: 5
                to: 100
                stepSize: 1
                snapMode: Slider.SnapAlways
                Accessible.name: qsTr("Video bitrate in megabits per second")
            }
            Label {
                Layout.preferredWidth: 81
                text: Math.round(rate.value) + " Mbps"
                font.pixelSize: 14
                horizontalAlignment: Text.AlignRight
                color: "#8aefce"
            }
        }
        RowLayout {
            Layout.fillWidth: true
            spacing: 6
            Switch {
                text: qsTr("Low latency")
                checked: sheet.lowDelay
                onToggled: sheet.lowDelay = checked
                Layout.fillWidth: true
            }
            Switch {
                text: qsTr("HDR")
                checked: sheet.hdrEnabled
                enabled: SystemProperties.supportsHdr
                onToggled: sheet.hdrEnabled = checked
                Layout.fillWidth: true
            }
            Switch {
                text: qsTr("Statistics")
                checked: sheet.statsEnabled
                onToggled: sheet.statsEnabled = checked
            }
        }
        Label {
            Layout.fillWidth: true
            Layout.minimumHeight: 51
            color: "#b5c2cd"
            font.pixelSize: 13
            lineHeight: 1.2
            wrapMode: Text.Wrap
            text: !sheet.choice ? qsTr("Your current mode is custom. Choose a preset to replace it, or cancel to keep it.") :
                  (sheet.choice.fps > Math.round(window.screen.refreshRate) && window.screen.refreshRate > 0 ?
                   qsTr("This screen reports %1 Hz. Select a compatible display mode for 120 fps. ").arg(Math.round(window.screen.refreshRate)) :
                   sheet.hdrEnabled ? qsTr("HDR needs support on the host, client and display. ") :
                   !SystemProperties.supportsHdr ? qsTr("HDR is unavailable on this setup. ") : "") +
                  (sheet.lowDelay ? qsTr("V-Sync and frame pacing are off. You may see tearing.") :
                                    qsTr("V-Sync and frame pacing smooth motion and can add delay."))
        }
        RowLayout {
            Layout.fillWidth: true
            Item { Layout.fillWidth: true }
            SuncatButton { text: qsTr("Cancel"); onClicked: sheet.reject() }
            SuncatButton {
                text: qsTr("Save settings")
                enabled: !!sheet.choice
                primary: true
                onClicked: sheet.save()
            }
        }
    }
}
