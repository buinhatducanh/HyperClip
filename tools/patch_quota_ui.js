const fs = require('fs');
const path = require('path');

const targetRoots = [
  'D:/HyperClip/HyperClip-TestCustomer-20260616-224538/app/_internal/qml',
  'D:/HyperClip/HyperClip-TestCustomer-20260616-224538/HyperClip-Data/.hyperclip/app/_internal/qml'
];

function norm(s) {
  return s.replace(/\r\n/g, '\n');
}

// 1. PATCH QuotaPoolCard.qml
for (const dir of targetRoots) {
  const filePath = path.join(dir, 'QuotaPoolCard.qml');
  if (!fs.existsSync(filePath)) continue;
  console.log('Patching ' + filePath + '...');
  let code = fs.readFileSync(filePath, 'utf8');
  code = norm(code);

  // A. Add forceResetQuota function if not present
  if (!code.includes('function forceResetQuota()')) {
    const fnTarget = norm(
'    function removeProject(projectId, name) {\n' +
'        confirmRemove.openFor(projectId, name || projectId, function(id) {\n' +
'            Qt.callLater(function() {\n' +
'                backend.send_command("project:remove", {"projectId": id})\n' +
'                if (toastService) toastService.show("Đã xoá project",\n' +
'                    id + " không còn trong pool quét", "info")\n' +
'                if (quota) quota.refresh_from_backend(backend)\n' +
'            })\n' +
'        })\n' +
'    }'
    );
    const fnReplacement = norm(
'    function removeProject(projectId, name) {\n' +
'        confirmRemove.openFor(projectId, name || projectId, function(id) {\n' +
'            Qt.callLater(function() {\n' +
'                backend.send_command("project:remove", {"projectId": id})\n' +
'                if (toastService) toastService.show("Đã xoá project",\n' +
'                    id + " không còn trong pool quét", "info")\n' +
'                if (quota) quota.refresh_from_backend(backend)\n' +
'            })\n' +
'        })\n' +
'    }\n' +
'\n' +
'    function forceResetQuota() {\n' +
'        Qt.callLater(function() {\n' +
'            if (typeof backend !== "undefined" && backend) {\n' +
'                const resp = backend.send_command("quota:forceReset", {})\n' +
'                if (typeof toastService !== "undefined" && toastService) {\n' +
'                    if (resp && resp.ok !== false) {\n' +
'                        toastService.show("Đã đặt lại Quota", "Đã làm mới sổ hạn mức hôm nay và mở khóa các project", "success")\n' +
'                    } else {\n' +
'                        toastService.show("Thông báo", (resp && (resp.error || resp.result)) || "Đã gửi lệnh đặt lại", "info")\n' +
'                    }\n' +
'                }\n' +
'            }\n' +
'            if (quota) {\n' +
'                quota.refresh_from_backend(backend)\n' +
'                quota.reload_projects(backend)\n' +
'            }\n' +
'        })\n' +
'    }'
    );
    if (code.includes(fnTarget)) {
      code = code.replace(fnTarget, fnReplacement);
      console.log('-> Added forceResetQuota() to ' + filePath);
    }
  }

  // B. Update modeLabel in QuotaPoolCard
  const modeTarget = norm(
'                    text: {\n' +
'                        if (!quota || quota.projectCount === 0) return "CHƯA CÓ PROJECT"\n' +
'                        if (quota.exhausted) return "HẾT QUOTA"\n' +
'                        if (quota.throttled) return "ĐANG GIÃN NHỊP"\n' +
'                        return "API — BÌNH THƯỜNG"\n' +
'                    }'
  );
  const modeReplacement = norm(
'                    text: {\n' +
'                        if (!quota || quota.projectCount === 0) return "CHƯA CÓ PROJECT"\n' +
'                        if (quota.exhausted) return "HẾT QUOTA API · 0-QUOTA DỰ PHÒNG HOẠT ĐỘNG"\n' +
'                        if (quota.throttled) return "ĐANG GIÃN NHỊP"\n' +
'                        return "API — BÌNH THƯỜNG"\n' +
'                    }'
  );
  if (code.includes(modeTarget)) {
    code = code.replace(modeTarget, modeReplacement);
    console.log('-> Updated modeLabel in ' + filePath);
  }

  // C. Add Reset Quota button in header of QuotaPoolCard
  const headerBtnTarget = norm(
'            IconButton {\n' +
'                iconName: "refresh"\n' +
'                iconSize: 12\n' +
'                Layout.preferredWidth: 28\n' +
'                Layout.preferredHeight: 24\n' +
'                ToolTip.text: "Nạp lại pool + số liệu"\n' +
'                ToolTip.visible: hovered\n' +
'                ToolTip.delay: 400\n' +
'                onClicked: if (quota) quota.reload_projects(backend)\n' +
'            }'
  );
  const headerBtnReplacement = norm(
'            IconButton {\n' +
'                iconName: "refresh"\n' +
'                iconSize: 12\n' +
'                Layout.preferredWidth: 28\n' +
'                Layout.preferredHeight: 24\n' +
'                ToolTip.text: "Nạp lại pool + số liệu"\n' +
'                ToolTip.visible: hovered\n' +
'                ToolTip.delay: 400\n' +
'                onClicked: if (quota) quota.reload_projects(backend)\n' +
'            }\n' +
'            IconButton {\n' +
'                iconName: "refresh"\n' +
'                label: "Reset Quota"\n' +
'                iconSize: 11\n' +
'                Layout.preferredHeight: 24\n' +
'                colorIdle: Theme.accent + "20"\n' +
'                colorHover: Theme.accent + "40"\n' +
'                border.color: Theme.accent\n' +
'                iconColorIdle: Theme.accent\n' +
'                ToolTip.text: "Làm mới và đồng bộ lại sổ Quota từ đầu ngày (forceReset)"\n' +
'                ToolTip.visible: hovered\n' +
'                ToolTip.delay: 400\n' +
'                onClicked: root.forceResetQuota()\n' +
'            }'
  );
  if (code.includes(headerBtnTarget) && !code.includes('label: "Reset Quota"')) {
    code = code.replace(headerBtnTarget, headerBtnReplacement);
    console.log('-> Added Reset Quota button in ' + filePath);
  }

  // D. Add Exhausted Notice Banner & Explanation footer
  const bannerTarget = norm(
'        Label {\n' +
'            visible: quota && quota.throttled && !quota.exhausted\n' +
'            Layout.fillWidth: true\n' +
'            wrapMode: Text.WordWrap\n' +
'            text: "Nhịp đang bị giãn để ngân sách đủ tới lúc reset. Muốn quét nhanh hơn: thêm project, hoặc đặt chính sách \\"n video/ngày\\" cho các kênh ít đăng."\n' +
'            color: "#FFD93D"\n' +
'            font.pixelSize: 11\n' +
'        }'
  );
  const bannerReplacement = norm(
'        Label {\n' +
'            visible: quota && quota.throttled && !quota.exhausted\n' +
'            Layout.fillWidth: true\n' +
'            wrapMode: Text.WordWrap\n' +
'            text: "Nhịp đang bị giãn để ngân sách đủ tới lúc reset. Muốn quét nhanh hơn: thêm project, hoặc đặt chính sách \\"n video/ngày\\" cho các kênh ít đăng."\n' +
'            color: "#FFD93D"\n' +
'            font.pixelSize: 11\n' +
'        }\n' +
'\n' +
'        // Banner thông báo rõ ràng khi HẾT QUOTA API\n' +
'        Rectangle {\n' +
'            Layout.fillWidth: true\n' +
'            visible: quota && quota.exhausted\n' +
'            radius: Theme.radiusMd\n' +
'            color: "#FF980018"\n' +
'            border.color: "#FF9800"\n' +
'            border.width: 1\n' +
'            implicitHeight: exhaustCol.implicitHeight + 16\n' +
'\n' +
'            ColumnLayout {\n' +
'                id: exhaustCol\n' +
'                anchors.fill: parent\n' +
'                anchors.margins: 10\n' +
'                spacing: 4\n' +
'\n' +
'                RowLayout {\n' +
'                    spacing: 6\n' +
'                    Icon { name: "info"; size: 13; color: "#FF9800" }\n' +
'                    Label {\n' +
'                        text: "HẾT QUOTA API HÔM NAY — HỆ THỐNG ĐANG QUÉT BẰNG 0-QUOTA (FAST SCAN / CDP)"\n' +
'                        color: "#FF9800"\n' +
'                        font.pixelSize: 11\n' +
'                        font.bold: true\n' +
'                    }\n' +
'                }\n' +
'\n' +
'                Label {\n' +
'                    Layout.fillWidth: true\n' +
'                    wrapMode: Text.WordWrap\n' +
'                    text: "• Hạn mức YouTube Data API v3 đã dùng hết trong ngày (hoặc đạt ngưỡng bảo vệ chống lỗi 429).\\n• Hệ thống tự động chuyển sang chế độ quét dự phòng 0-Quota (Fast Scan / CDP Subscriptions Feed) để bắt video mới.\\n• Quá trình TẢI VIDEO (yt-dlp) và RENDER hoàn toàn MIỄN PHÍ và tiếp tục chạy bình thường."\n' +
'                    color: Theme.text\n' +
'                    font.pixelSize: 11\n' +
'                }\n' +
'            }\n' +
'        }\n' +
'\n' +
'        // Chú thích phân biệt Quota quét API vs Tải video\n' +
'        RowLayout {\n' +
'            Layout.fillWidth: true\n' +
'            spacing: 6\n' +
'            Icon { name: "info"; size: 12; color: Theme.textMuted }\n' +
'            Label {\n' +
'                text: "💡 Quota units chỉ tính cho việc quét dò tìm video qua Google Data API v3. Quá trình Tải video (yt-dlp) dùng 0 unit."\n' +
'                color: Theme.textMuted\n' +
'                font.pixelSize: 10\n' +
'                Layout.fillWidth: true\n' +
'                wrapMode: Text.WordWrap\n' +
'            }\n' +
'        }'
  );
  if (code.includes(bannerTarget) && !code.includes('HẾT QUOTA API HÔM NAY')) {
    code = code.replace(bannerTarget, bannerReplacement);
    console.log('-> Added banner & explanation note to ' + filePath);
  }

  // E. Update Title in QuotaPoolCard
  const titleTarget = norm('text: "LÕI QUÉT — GOOGLE CLOUD"');
  const titleReplacement = norm('text: "LÕI QUÉT — YOUTUBE DATA API v3 (GCP)"');
  if (code.includes(titleTarget)) {
    code = code.replace(titleTarget, titleReplacement);
    console.log('-> Updated title in ' + filePath);
  }

  fs.writeFileSync(filePath, code, 'utf8');
}

// 2. PATCH ScanCorePanel.qml
for (const dir of targetRoots) {
  const filePath = path.join(dir, 'ScanCorePanel.qml');
  if (!fs.existsSync(filePath)) continue;
  console.log('Patching ' + filePath + '...');
  let code = fs.readFileSync(filePath, 'utf8');
  code = norm(code);

  // A. Add forceResetQuota function if not present
  if (!code.includes('function forceResetQuota()')) {
    const fnTarget = norm('    // Wizard ở gốc trang (không lồng trong ListView/ScrollView)');
    const fnReplacement = norm(
'    function forceResetQuota() {\n' +
'        Qt.callLater(function() {\n' +
'            if (typeof backend !== "undefined" && backend) {\n' +
'                const resp = backend.send_command("quota:forceReset", {})\n' +
'                if (typeof toastService !== "undefined" && toastService) {\n' +
'                    if (resp && resp.ok !== false) {\n' +
'                        toastService.show("Đã đặt lại Quota", "Đã làm mới sổ hạn mức hôm nay và mở khóa các project", "success")\n' +
'                    } else {\n' +
'                        toastService.show("Thông báo", (resp && (resp.error || resp.result)) || "Đã gửi lệnh đặt lại", "info")\n' +
'                    }\n' +
'                }\n' +
'            }\n' +
'            if (quota) {\n' +
'                quota.refresh_from_backend(backend)\n' +
'                quota.reload_projects(backend)\n' +
'            }\n' +
'        })\n' +
'    }\n\n' +
'    // Wizard ở gốc trang (không lồng trong ListView/ScrollView)'
    );
    if (code.includes(fnTarget)) {
      code = code.replace(fnTarget, fnReplacement);
      console.log('-> Added forceResetQuota() to ' + filePath);
    }
  }

  // B. Update modeLabel in ScanCorePanel
  const modeTarget = norm(
'                    text: {\n' +
'                        if (!quota || quota.projectCount === 0) return "CHƯA CÓ PROJECT"\n' +
'                        if (quota.exhausted) return "HẾT QUOTA"\n' +
'                        if (quota.throttled) return "ĐANG GIÃN NHỊP"\n' +
'                        return "API — BÌNH THƯỜNG"\n' +
'                    }'
  );
  const modeReplacement = norm(
'                    text: {\n' +
'                        if (!quota || quota.projectCount === 0) return "CHƯA CÓ PROJECT"\n' +
'                        if (quota.exhausted) return "HẾT QUOTA API · 0-QUOTA DỰ PHÒNG HOẠT ĐỘNG"\n' +
'                        if (quota.throttled) return "ĐANG GIÃN NHỊP"\n' +
'                        return "API — BÌNH THƯỜNG"\n' +
'                    }'
  );
  if (code.includes(modeTarget)) {
    code = code.replace(modeTarget, modeReplacement);
    console.log('-> Updated modeLabel in ' + filePath);
  }

  // C. Add Reset Quota button in header of ScanCorePanel
  const headerTarget = norm(
'            Label {\n' +
'                text: quota && quota.projectCount > 0\n' +
'                    ? ("reset quota sau " + quota.resetCountdownStr)\n' +
'                    : ""\n' +
'                color: Theme.textMuted\n' +
'                font.pixelSize: 12\n' +
'                Layout.alignment: Qt.AlignVCenter\n' +
'            }'
  );
  const headerReplacement = norm(
'            Label {\n' +
'                text: quota && quota.projectCount > 0\n' +
'                    ? ("reset quota sau " + quota.resetCountdownStr)\n' +
'                    : ""\n' +
'                color: Theme.textMuted\n' +
'                font.pixelSize: 12\n' +
'                Layout.alignment: Qt.AlignVCenter\n' +
'            }\n' +
'            IconButton {\n' +
'                iconName: "refresh"\n' +
'                label: "Reset Quota"\n' +
'                iconSize: 11\n' +
'                Layout.preferredHeight: 26\n' +
'                colorIdle: Theme.accent + "20"\n' +
'                colorHover: Theme.accent + "40"\n' +
'                border.color: Theme.accent\n' +
'                iconColorIdle: Theme.accent\n' +
'                ToolTip.text: "Đồng bộ lại sổ Quota từ đầu ngày (forceReset)"\n' +
'                ToolTip.visible: hovered\n' +
'                ToolTip.delay: 400\n' +
'                onClicked: root.forceResetQuota()\n' +
'            }'
  );
  if (code.includes(headerTarget) && !code.includes('label: "Reset Quota"')) {
    code = code.replace(headerTarget, headerReplacement);
    console.log('-> Added Reset Quota button in ' + filePath);
  }

  // D. Add Exhausted Notice Banner & Explanation footer in ScanCorePanel
  const bannerTarget = norm(
'                Label {\n' +
'                    visible: quota && quota.throttled && !quota.exhausted\n' +
'                    Layout.fillWidth: true\n' +
'                    wrapMode: Text.WordWrap\n' +
'                    text: "Nhịp đang bị giãn để ngân sách đủ tới lúc reset. Muốn quét nhanh hơn: thêm project, hoặc đặt chính sách \\"n video/ngày\\" cho các kênh ít đăng."\n' +
'                    color: "#FFD93D"\n' +
'                    font.pixelSize: 11\n' +
'                }'
  );
  const bannerReplacement = norm(
'                Label {\n' +
'                    visible: quota && quota.throttled && !quota.exhausted\n' +
'                    Layout.fillWidth: true\n' +
'                    wrapMode: Text.WordWrap\n' +
'                    text: "Nhịp đang bị giãn để ngân sách đủ tới lúc reset. Muốn quét nhanh hơn: thêm project, hoặc đặt chính sách \\"n video/ngày\\" cho các kênh ít đăng."\n' +
'                    color: "#FFD93D"\n' +
'                    font.pixelSize: 11\n' +
'                }\n' +
'\n' +
'                // Banner thông báo rõ ràng khi HẾT QUOTA API\n' +
'                Rectangle {\n' +
'                    Layout.fillWidth: true\n' +
'                    visible: quota && quota.exhausted\n' +
'                    radius: Theme.radiusMd\n' +
'                    color: "#FF980018"\n' +
'                    border.color: "#FF9800"\n' +
'                    border.width: 1\n' +
'                    implicitHeight: exhaustCol.implicitHeight + 16\n' +
'\n' +
'                    ColumnLayout {\n' +
'                        id: exhaustCol\n' +
'                        anchors.fill: parent\n' +
'                        anchors.margins: 10\n' +
'                        spacing: 4\n' +
'\n' +
'                        RowLayout {\n' +
'                            spacing: 6\n' +
'                            Icon { name: "info"; size: 13; color: "#FF9800" }\n' +
'                            Label {\n' +
'                                text: "HẾT QUOTA API HÔM NAY — TỰ ĐỘNG CHUYỂN SANG QUÉT 0-QUOTA (FAST SCAN / CDP)"\n' +
'                                color: "#FF9800"\n' +
'                                font.pixelSize: 11\n' +
'                                font.bold: true\n' +
'                            }\n' +
'                        }\n' +
'\n' +
'                        Label {\n' +
'                            Layout.fillWidth: true\n' +
'                            wrapMode: Text.WordWrap\n' +
'                            text: "• Hạn mức YouTube Data API v3 đã dùng hết trong ngày (hoặc đạt ngưỡng bảo vệ chống lỗi 429).\\n• Hệ thống tự động chuyển sang chế độ quét dự phòng 0-Quota (Fast Scan / CDP Subscriptions Feed) để tiếp tục bắt video mới.\\n• Luồng TẢI VIDEO (yt-dlp) và RENDER hoàn toàn MIỄN PHÍ và tiếp tục chạy bình thường."\n' +
'                            color: Theme.text\n' +
'                            font.pixelSize: 11\n' +
'                        }\n' +
'                    }\n' +
'                }\n' +
'\n' +
'                // Chú thích phân biệt rõ Quota quét vs Tải video\n' +
'                RowLayout {\n' +
'                    Layout.fillWidth: true\n' +
'                    spacing: 6\n' +
'                    Icon { name: "info"; size: 12; color: Theme.textMuted }\n' +
'                    Label {\n' +
'                        text: "💡 Quota units chỉ tính cho các lượt gửi request dò tìm video qua Google Data API v3. Việc tải video về máy (Download) qua yt-dlp không sử dụng Quota API này."\n' +
'                        color: Theme.textMuted\n' +
'                        font.pixelSize: 11\n' +
'                        Layout.fillWidth: true\n' +
'                        wrapMode: Text.WordWrap\n' +
'                    }\n' +
'                }'
  );
  if (code.includes(bannerTarget) && !code.includes('HẾT QUOTA API HÔM NAY')) {
    code = code.replace(bannerTarget, bannerReplacement);
    console.log('-> Added banner & explanation note to ' + filePath);
  }

  fs.writeFileSync(filePath, code, 'utf8');
}

// 3. Reset quota_ledger.json to today's date if outdated
const todayStr = new Date().toISOString().slice(0, 10);
const ledgerPaths = [
  'D:/HyperClip/HyperClip-TestCustomer-20260616-224538/HyperClip-Data/.hyperclip/quota_ledger.json',
  'D:/HyperClip/HyperClip-Data/.hyperclip/quota_ledger.json',
  'D:/HyperClip/HyperClip-TestCustomer-20260616-224538/app/data/.hyperclip/quota_ledger.json'
];

for (const lp of ledgerPaths) {
  if (!fs.existsSync(lp)) continue;
  try {
    const raw = fs.readFileSync(lp, 'utf8');
    const ledger = JSON.parse(raw);
    if (ledger.dayKey !== todayStr || Object.values(ledger.projects || {}).some(p => p.usedToday >= 9500)) {
      console.log(`Resetting quota ledger ${lp} from dayKey ${ledger.dayKey} to ${todayStr}...`);
      ledger.dayKey = todayStr;
      if (ledger.projects) {
        for (const [k, p] of Object.entries(ledger.projects)) {
          p.usedToday = 0;
          p.blockedDay = '';
          p.lastError = '';
          p.blockedAtMs = 0;
        }
      }
      fs.writeFileSync(lp, JSON.stringify(ledger, null, 2), 'utf8');
      console.log(`-> Successfully reset ${lp} for ${todayStr}`);
    }
  } catch (err) {
    console.error(`Error resetting ${lp}:`, err);
  }
}

console.log('=== All patches applied successfully! ===');

