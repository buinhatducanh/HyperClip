// src/ui/qml/CanvaBackgroundCard.qml
// Card điều khiển trực quan cho Background Canva làm mờ (Split-Hook 9:16)
import QtQuick
import QtQuick.Layouts
import QtQuick.Controls
import QtQuick.Dialogs

SettingsCard {
    id: card
    title: "CẤU HÌNH NỀN CANVA LÀM MỜ (SPLIT-HOOK 9:16)"

    property bool isCustomBgActive: false
    property string customBgPath: ""

    function syncSettings() {
        if (typeof backend !== "undefined" && backend) {
            try {
                backend.send_command_async("settings:update", {
                    "canvaCustomBgEnabled": card.isCustomBgActive,
                    "canvaCustomBgPath": card.customBgPath
                });
            } catch(e) {}
        }
        if (settings) {
            try { settings.canvaCustomBgEnabled = card.isCustomBgActive } catch(e) {}
            try { settings.canvaCustomBgPath = card.customBgPath } catch(e) {}
        }
    }

    Component.onCompleted: {
        if (typeof backend !== "undefined" && backend) {
            try {
                var rawRes = backend.send_command("settings:get");
                var res = (rawRes && rawRes.settings) ? rawRes.settings : ((rawRes && rawRes.result) ? rawRes.result : rawRes);
                if (res) {
                    if (typeof res.canvaCustomBgEnabled === "boolean") {
                        card.isCustomBgActive = res.canvaCustomBgEnabled;
                    }
                    if (typeof res.canvaCustomBgPath === "string") {
                        card.customBgPath = res.canvaCustomBgPath;
                    }
                }
            } catch(e) {}
        }
    }

    ColumnLayout {
        Layout.fillWidth: true
        spacing: Theme.spacingMd

        // ─── HÀNG BẬT/TẮT CHẾ ĐỘ ───
        RowLayout {
            Layout.fillWidth: true
            spacing: Theme.spacingMd

            ColumnLayout {
                Layout.fillWidth: true
                spacing: 4

                Label {
                    text: "Chế độ nền Background làm mờ"
                    color: Theme.text
                    font.pixelSize: Theme.textMd
                    font.bold: true
                }
                Label {
                    text: card.isCustomBgActive 
                        ? "Đang chọn Kiểu 2: Sử dụng ảnh tùy chỉnh (Tự động Scale thông minh Aspect-Fill không méo hình)"
                        : "Đang chọn Kiểu 1: Mặc định tự động lấy Thumbnail của từng video YouTube làm nền mờ"
                    color: card.isCustomBgActive ? Theme.accent : Theme.success
                    font.pixelSize: Theme.textSm
                }
            }

            Rectangle {
                Layout.preferredHeight: 24
                Layout.preferredWidth: modeBadge.implicitWidth + 16
                radius: 12
                color: card.isCustomBgActive ? Qt.rgba(0, 0.898, 1, 0.15) : Qt.rgba(0.188, 0.647, 0.322, 0.15)
                border.color: card.isCustomBgActive ? Theme.accent : Theme.success
                border.width: 1

                Label {
                    id: modeBadge
                    anchors.centerIn: parent
                    text: card.isCustomBgActive ? "Kiểu 2: Tự chọn ảnh" : "Kiểu 1: Mặc định (YouTube)"
                    color: card.isCustomBgActive ? Theme.accent : Theme.success
                    font.pixelSize: 11
                    font.bold: true
                }
            }

            Switch {
                checked: card.isCustomBgActive
                onToggled: {
                    card.isCustomBgActive = checked;
                    card.syncSettings();
                }
            }
        }

        // ─── KHU VỰC CHỌN ẢNH TÙY CHỈNH (HIỆN KHI BẬT KIỂU 2) ───
        Rectangle {
            visible: card.isCustomBgActive
            Layout.fillWidth: true
            Layout.preferredHeight: 140
            color: Qt.rgba(1, 1, 1, 0.03)
            border.color: Theme.border
            border.width: 1
            radius: Theme.radiusMd

            RowLayout {
                anchors.fill: parent
                anchors.margins: 12
                spacing: 16

                // Khung Preview tỉ lệ 9:16
                Rectangle {
                    Layout.preferredWidth: 64
                    Layout.preferredHeight: 114
                    color: "#0a0a0c"
                    border.color: card.customBgPath ? Theme.accent : Theme.border
                    border.width: 1
                    radius: 6
                    clip: true

                    Image {
                        anchors.fill: parent
                        source: card.customBgPath ? ("file:///" + card.customBgPath.replace(/\\/g, "/")) : ""
                        fillMode: Image.PreserveAspectCrop
                        visible: card.customBgPath !== ""
                    }

                    Label {
                        anchors.centerIn: parent
                        text: "Chưa có\nảnh"
                        color: Theme.textMuted
                        font.pixelSize: 10
                        horizontalAlignment: Text.AlignHCenter
                        visible: !card.customBgPath
                    }
                }

                // Chi tiết file & các nút bấm
                ColumnLayout {
                    Layout.fillWidth: true
                    spacing: 8

                    Label {
                        text: "Ảnh nền tùy chỉnh (Background Image):"
                        color: Theme.text
                        font.pixelSize: Theme.textSm
                        font.bold: true
                    }

                    Rectangle {
                        Layout.fillWidth: true
                        Layout.preferredHeight: 32
                        color: Qt.rgba(0, 0, 0, 0.3)
                        border.color: Theme.border
                        radius: 4

                        Label {
                            anchors.fill: parent
                            anchors.leftMargin: 8
                            anchors.rightMargin: 8
                            verticalAlignment: Text.AlignVCenter
                            text: card.customBgPath ? card.customBgPath : "Bấm nút 'Chọn ảnh...' bên dưới để tải ảnh từ máy tính (JPG, PNG, WEBP)"
                            color: card.customBgPath ? Theme.text : Theme.textMuted
                            font.pixelSize: 12
                            elide: Text.ElideMiddle
                        }
                    }

                    RowLayout {
                        spacing: 8

                        Button {
                            text: "📁 Chọn ảnh từ máy tính..."
                            highlighted: true
                            onClicked: fileDialog.open()
                        }

                        Button {
                            text: "✕ Xóa ảnh (Về mặc định)"
                            visible: card.customBgPath !== ""
                            onClicked: {
                                card.customBgPath = "";
                                card.syncSettings();
                            }
                        }

                        Item { Layout.fillWidth: true }

                        Label {
                            text: "★ Hệ thống tự động Scale thông minh (Aspect-Fill) không làm méo ảnh"
                            color: Theme.textMuted
                            font.pixelSize: 11
                        }
                    }
                }
            }
        }
    }

    FileDialog {
        id: fileDialog
        title: "Chọn ảnh nền cho Canva (JPG, PNG, WEBP)"
        nameFilters: ["File hình ảnh (*.jpg *.png *.jpeg *.webp)"]
        onAccepted: {
            var path = selectedFile.toString().replace(/^file:\/\/\//, "");
            // Windows path adjustment
            if (path.indexOf(":") === -1 && path.charAt(0) === "/") {
                path = path.substring(1);
            }
            path = decodeURIComponent(path).replace(/\//g, "\\");
            card.customBgPath = path;
            card.syncSettings();
        }
    }
}

