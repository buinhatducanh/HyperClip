const fs = require('fs');
const path = require('path');

const canonicalFile = path.resolve(
  __dirname,
  '..',
  'HyperClip-TestCustomer-20260616-224538',
  'app',
  '_internal',
  'resources',
  'innertube_helper.js'
);

if (!fs.existsSync(canonicalFile)) {
  console.error(`Canonical helper not found: ${canonicalFile}`);
  process.exit(1);
}

let content = fs.readFileSync(canonicalFile, 'utf8');
const usesCrlf = content.includes('\r\n');
content = content.replace(/\r\n/g, '\n');

// 1. Clean UTF-8 replacement for isRelativeTimeText and parseRelativeTime
const cleanFunctions = `function isRelativeTimeText(text) {
  if (!text) return false;
  const clean = text.toLowerCase();
  const indicators = [
    'ago', 'trước', '前', '전', 'hour', 'min', 'day', 'week', 'month', 'year',
    'giây', 'phút', 'giờ', 'ngày', 'tuần', 'tháng', 'năm',
    '秒', '分', '時', '時間', '日', '週', '月', '年',
    '초', '분', '시', '시간', '일', '주', '달', '해',
    'seconds', 'minutes', 'hours', 'days', 'weeks', 'months', 'years',
    'new', 'mới', 'vừa xong', 'just now', '新着', '新し', 'ライブ', '生放送', '配信中', '公開中',
    'プレミア', '視聴中', '새로운', '새 동영상', '방금', '최신', '실시간', '라이브', '최초 공개',
    'live', 'trực tiếp', 'đang phát', 'premiering', 'công chiếu', 'watching', 'đang xem'
  ];
  return indicators.some(ind => clean.includes(ind));
}

function parseRelativeTime(text) {
  if (!text) return 0;
  const cleanText = text.replace(/\\u00a0/g, ' ').trim().toLowerCase();

  // LIVE / premiering-now with a viewer count: "1,234 watching", "1.2천명 시청 중",
  // "3.4K đang xem" — digits are a VIEWER COUNT, not an age. Without this the
  // digit branch below returns 0 (no time unit matches) and a premiere that just
  // went live is never re-detected until it ends.
  if (/\\d/.test(cleanText)) {
    const liveMarkers = ['watching', '시청 중', 'đang xem', 'trực tiếp', 'đang phát', 'live now', '配信中', '視聴中', 'ライブ', '라이브', '실시간', '생방송', 'viewers', 'en directo'];
    const hasPast = ['ago', 'trước', '前', '전'].some(m => cleanText.includes(m));
    if (!hasPast && liveMarkers.some(m => cleanText.includes(m))) {
      return Date.now();
    }
  }

  // UPCOMING premieres/scheduled streams: "Premieres in 5 minutes", "5분 후 최초 공개",
  // "Công chiếu sau 5 phút", "7/13 21:00 にプレミア公開" — future times must NOT be
  // parsed as "X ago" (the digit branch below would return now-5min and the video
  // would pass the age filter, then loop on yt-dlp "Premieres in..." failures).
  // Return 0 = unknown publish time → Rust age filter skips it until it goes live.
  // Past forms ("Premiered 3 hours ago", "Đã công chiếu 3 giờ trước", "3시간 전에
  // 최초 공개") contain a past marker and fall through to normal parsing.
  if (/\\d/.test(cleanText)) {
    const hasPastMarker = ['ago', 'trước', '前', '전'].some(m => cleanText.includes(m));
    const upcomingMarkers = ['premiere', 'scheduled', '최초 공개', '공개 예정', 'プレミア公開', '公開予定', 'công chiếu', 'estreno', 'première'];
    if (!hasPastMarker && upcomingMarkers.some(m => cleanText.includes(m))) {
      return 0;
    }
  }

  // Split by common delimiters to isolate the relative time part
  const parts = cleanText.split(/[\\u2022\\u00b7\\u2023\\u2043|•·-]/);
  let timePart = cleanText;
  
  // Look for the part that contains relative time indicators
  const indicators = ['ago', 'trước', '前', '전', 'hour', 'min', 'day', 'week', 'month', 'year', 'giây', 'phút', 'giờ', 'ngày', 'tuần', 'tháng', 'năm', '秒', '分', '時', '時間', '日', '週', '月', '年', '초', '분', '시', '시간', '일', '주', '달', '해'];
  for (const part of parts) {
    const trimmedPart = part.trim();
    if (indicators.some(ind => trimmedPart.includes(ind))) {
      timePart = trimmedPart;
      break;
    }
  }
  
  // Handle "New", "Mới", "Live", "Trực tiếp", "Đang phát trực tiếp", etc., if no numeric digit is present
  if (!/\\d/.test(timePart)) {
    if (
      timePart.includes('new') || 
      timePart.includes('mới') || 
      timePart.includes('vừa xong') ||
      timePart.includes('just now') ||
      // Japanese
      timePart.includes('新着') ||
      timePart.includes('新し') ||
      timePart.includes('ライブ') ||
      timePart.includes('生放送') ||
      timePart.includes('配信中') ||
      timePart.includes('公開中') ||
      timePart.includes('プレミア') ||
      timePart.includes('視聴中') ||
      // Korean
      timePart.includes('새로운') ||
      timePart.includes('새 동영상') ||
      timePart.includes('방금') ||
      timePart.includes('최신') ||
      timePart.includes('실시간') ||
      timePart.includes('라이브') ||
      timePart.includes('최초 공개') ||
      timePart.includes('시청 중') ||
      // Existing defaults
      timePart === 'live' || 
      timePart.includes('trực tiếp') || 
      timePart.includes('đang phát') || 
      timePart.includes('premiering') || 
      timePart.includes('công chiếu') ||
      timePart.includes('watching') ||
      timePart.includes('đang xem')
    ) {
      return Date.now();
    }
  }
  
  const m = timePart.match(/(\\d+)\\s*(.+)/);
  if (m) {
    const val = parseInt(m[1], 10);
    const unit = m[2].trim();
    const now = Date.now();
    
    // Seconds — includes abbreviated "5s ago" format (YouTube sometimes uses it)
    if (
      unit.startsWith('second') || unit.startsWith('sec') || unit === 's ago' ||
      unit.startsWith('s ') || unit.includes('giây') || 
      unit.includes('秒') || unit.includes('초') || unit.includes('sekunde') || 
      unit.includes('segundo') || unit.includes('секунд')
    ) {
      return now - val * 1000;
    }
    // Minutes
    if (
      unit.startsWith('minute') || unit.startsWith('min') || unit.includes('phút') || 
      unit.includes('分') || unit.includes('분') || unit.includes('minute') || 
      unit.includes('minuto') || unit.includes('минут')
    ) {
      return now - val * 60 * 1000;
    }
    // Hours
    if (
      unit.startsWith('hour') || unit.startsWith('hr') || unit.includes('giờ') || 
      unit.includes('時間') || unit.includes('時') || unit.includes('시간') || unit.includes('시') || unit.includes('stunde') || 
      unit.includes('heure') || unit.includes('hora') || unit.includes('час')
    ) {
      return now - val * 3600 * 1000;
    }
    // Days
    if (
      unit.startsWith('day') || unit.includes('ngày') || unit.includes('日') || 
      unit.includes('일') || unit.includes('tag') || unit.includes('jour') || 
      unit.includes('día') || unit.includes('дне') || unit.includes('суток')
    ) {
      return now - val * 86400 * 1000;
    }
    // Weeks
    if (
      unit.startsWith('week') || unit.startsWith('wk') || unit.includes('tuần') || 
      unit.includes('週') || unit.includes('주') || unit.includes('woche') || 
      unit.includes('semaine') || unit.includes('semana') || unit.includes('недел')
    ) {
      return now - val * 604800 * 1000;
    }
    // Months
    if (
      unit.startsWith('month') || unit.startsWith('mo') || unit.includes('tháng') || 
      unit.includes('月') || unit.includes('개월') || unit.includes('달') || 
      unit.includes('monat') || unit.includes('mois') || unit.includes('mes') || 
      unit.includes('месяц')
    ) {
      return now - val * 2592000 * 1000;
    }
    // Years
    if (
      unit.startsWith('year') || unit.startsWith('yr') || unit.includes('năm') || 
      unit.includes('年') || unit.includes('년') || unit.includes('jahr') || 
      unit.includes('an') || unit.includes('año') || unit.includes('лет') || 
      unit.includes('год')
    ) {
      return now - val * 31536000 * 1000;
    }
  }
  
  // Return 1 if there is text, representing a non-empty but non-relative/fixed date string (old video)
  return 1;
}`;

// Find start of isRelativeTimeText and start of extractPublishedAtFromLockup
const startIdx = content.indexOf('function isRelativeTimeText(text)');
const endIdx = content.indexOf('function extractPublishedAtFromLockup(lv)');

if (startIdx === -1 || endIdx === -1) {
  console.error('Could not locate function boundaries for isRelativeTimeText / parseRelativeTime');
  process.exit(1);
}

content = content.slice(0, startIdx) + cleanFunctions + '\n\n' + content.slice(endIdx);
console.log('-> Restored clean UTF-8 isRelativeTimeText and parseRelativeTime');

// 2. Enhance extractPublishedAtFromLockup to handle text runs and loose metadataParts
const oldExtractFromLockup = `function extractPublishedAtFromLockup(lv) {
  const metadata = lv.metadata?.lockupMetadataViewModel?.metadata?.contentMetadataViewModel 
                || lv.metadata?.metadata;
  if (!metadata) return 0;
  
  const rows = metadata.metadataRows || metadata.metadata_rows;
  if (!rows) return 0;

  let hasFallback = false;
  for (const row of rows) {
    const parts = row.metadataParts || row.metadata_parts;
    if (!parts) continue;
    for (const part of parts) {
      const text = part.text?.content || part.text?.text || (typeof part.text === 'string' ? part.text : '');
      const parsed = parseRelativeTime(text);
      if (parsed > 1) {
        return parsed;
      } else if (parsed === 1) {
        hasFallback = true;
      }
    }
  }
  return hasFallback ? 1 : 0;
}`;

const newExtractFromLockup = `function extractPublishedAtFromLockup(lv) {
  const metadata = lv.metadata?.lockupMetadataViewModel?.metadata?.contentMetadataViewModel 
                || lv.metadata?.lockupMetadataViewModel?.metadata
                || lv.lockupMetadataViewModel?.metadata?.contentMetadataViewModel
                || lv.metadata?.contentMetadataViewModel
                || lv.metadata?.metadata;
  if (!metadata) return 0;
  
  const rows = metadata.metadataRows || metadata.metadata_rows || (metadata.metadataParts ? [metadata] : []);
  if (!rows || rows.length === 0) return 0;

  let hasFallback = false;
  for (const row of rows) {
    const parts = row.metadataParts || row.metadata_parts;
    if (!parts) continue;
    for (const part of parts) {
      const text = part.text?.content || part.text?.text || part.text?.runs?.[0]?.text || (typeof part.text === 'string' ? part.text : '');
      const parsed = parseRelativeTime(text);
      if (parsed > 1) {
        return parsed;
      } else if (parsed === 1) {
        hasFallback = true;
      }
    }
  }
  return hasFallback ? 1 : 0;
}`;

if (content.includes(oldExtractFromLockup)) {
  content = content.replace(oldExtractFromLockup, newExtractFromLockup);
  console.log('-> Enhanced extractPublishedAtFromLockup');
} else {
  console.log('-> Note: extractPublishedAtFromLockup not exact match, skipping enhancement');
}

// 3. Fix strategyChannelVideos: DO NOT falsify publishedAt with Date.now()!
const oldChannelVideosBlock = `      if (lv) {
        const v = extractFromLockupView(lv);
        if (v && v.videoId) {
          if (!v.upcoming && (!v.publishedAt || v.publishedAt <= 1)) {
            v.publishedAt = Date.now();
          }
          out.push(v);
        }
        continue;
      }
      const vr = richItem?.videoRenderer || item?.videoRenderer || item?.gridVideoRenderer;
      if (vr) {
        const vid = vr.videoId;
        if (vid) {
          const title = vr.title?.runs?.[0]?.text || vr.title?.simpleText || '';
          const publishedText = vr.publishedTimeText?.simpleText || vr.publishedTimeText?.runs?.[0]?.text || '';
          const publishedAt = parseRelativeTime(publishedText) || Date.now();
          out.push({
            videoId: vid,
            title,
            publishedAt,
            thumbnailUrl: \`https://i.ytimg.com/vi/\${vid}/hqdefault.jpg\`,
            durationSec: 0,
            upcoming: false,
            scheduleText: ''
          });
        }
      }`;

const newChannelVideosBlock = `      if (lv) {
        const v = extractFromLockupView(lv);
        if (v && v.videoId) {
          // Do not fake publishedAt with Date.now()! Preserving true timestamp or 1/0
          // ensures that autoDownloadMaxAgeMinutes strictly filters out older videos.
          out.push(v);
        }
        continue;
      }
      const vr = richItem?.videoRenderer || item?.videoRenderer || item?.gridVideoRenderer;
      if (vr) {
        const vid = vr.videoId;
        if (vid) {
          const title = vr.title?.runs?.[0]?.text || vr.title?.simpleText || '';
          const publishedText = vr.publishedTimeText?.simpleText || vr.publishedTimeText?.runs?.[0]?.text || '';
          const publishedAt = parseRelativeTime(publishedText) || 0;
          out.push({
            videoId: vid,
            title,
            publishedAt,
            thumbnailUrl: \`https://i.ytimg.com/vi/\${vid}/hqdefault.jpg\`,
            durationSec: 0,
            upcoming: false,
            scheduleText: ''
          });
        }
      }`;

if (content.includes(oldChannelVideosBlock)) {
  content = content.replace(oldChannelVideosBlock, newChannelVideosBlock);
  console.log('-> Fixed strategyChannelVideos (removed fake Date.now())');
} else {
  console.error('Could not find oldChannelVideosBlock in canonical file!');
  process.exit(1);
}

if (usesCrlf) {
  content = content.replace(/\n/g, '\r\n');
}

// Write back canonical file
fs.writeFileSync(canonicalFile, content, 'utf8');
console.log('Successfully updated canonical file:', canonicalFile);

// Synchronize to all targets
const workspaceRoot = path.resolve(__dirname, '..');
const targets = [
  path.resolve(workspaceRoot, 'HyperClip-TestCustomer-20260616-224538', 'app', '_internal', 'innertube_helper.js'),
  path.resolve('D:/HyperClip/HyperClip-TestCustomer-20260616-224538/app/_internal/innertube_helper.js'),
  path.resolve('D:/HyperClip/HyperClip-TestCustomer-20260616-224538/HyperClip-Data/.hyperclip/app/_internal/resources/innertube_helper.js'),
  path.resolve('D:/HyperClip/HyperClip-TestCustomer-20260616-224538/HyperClip-Data/.hyperclip/HyperClip-Patch-render-fix-20260728-171306/app/_internal/resources/innertube_helper.js'),
];

for (const targetFile of targets) {
  if (path.resolve(targetFile) === path.resolve(canonicalFile)) continue;
  if (!fs.existsSync(path.dirname(targetFile))) continue;
  fs.writeFileSync(targetFile, content, 'utf8');
  console.log('Synchronized:', targetFile);
}

console.log('All targets successfully updated!');
