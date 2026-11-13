const fs = require('fs');
const path = require('path');

console.log('=== HyperClip Smart Seen & History Consolidation Engine ===');

const baseDir = path.resolve(__dirname, '..');
const dotHyperclip = path.join(baseDir, 'HyperClip-TestCustomer-20260616-224538', 'HyperClip-Data', '.hyperclip');
const chFile = path.join(dotHyperclip, 'channels', 'channels.json');
const wsFile = path.join(dotHyperclip, 'workspaces.json');
const mediaDir = path.join(baseDir, 'HyperClip-TestCustomer-20260616-224538', 'HyperClip-Data', 'media');

const primarySeenFile = path.join(dotHyperclip, 'channels', 'seen.json');
const fallbackSeenFile = path.join(baseDir, 'HyperClip-TestCustomer-20260616-224538', 'app', 'data', '.hyperclip', 'channels', 'seen.json');

function isValidVideoId(id) {
  return typeof id === 'string' && /^[A-Za-z0-9_-]{11}$/.test(id);
}

// 1. Load channels metadata
let channels = [];
if (fs.existsSync(chFile)) {
  try {
    const chData = JSON.parse(fs.readFileSync(chFile, 'utf8'));
    channels = chData.channels || [];
  } catch (e) {
    console.error('Error reading channels.json:', e.message);
  }
}

// 2. Load workspaces
let workspaces = [];
if (fs.existsSync(wsFile)) {
  try {
    const wsData = JSON.parse(fs.readFileSync(wsFile, 'utf8'));
    workspaces = wsData.workspaces || [];
  } catch (e) {
    console.error('Error reading workspaces.json:', e.message);
  }
}

// 3. Load existing seen sources
let sPrimary = {};
if (fs.existsSync(primarySeenFile)) {
  try {
    sPrimary = JSON.parse(fs.readFileSync(primarySeenFile, 'utf8')).channels || {};
  } catch (e) {}
}

let sFallback = {};
if (fs.existsSync(fallbackSeenFile)) {
  try {
    sFallback = JSON.parse(fs.readFileSync(fallbackSeenFile, 'utf8')).channels || {};
  } catch (e) {}
}

// 4. Build unified channels map
const allChannelKeys = new Set();
channels.forEach(ch => allChannelKeys.add(ch.id));
Object.keys(sPrimary).forEach(k => { if (k) allChannelKeys.add(k); });
Object.keys(sFallback).forEach(k => { if (k) allChannelKeys.add(k); });

// Discard empty key ""
allChannelKeys.delete('');

const channelMetaById = new Map();
channels.forEach(ch => channelMetaById.set(ch.id, ch));

const consolidatedChannels = {};
let totalValidSeen = 0;
let recoveredFromDisk = 0;

for (const chId of allChannelKeys) {
  const ids = new Set();
  const chMeta = channelMetaById.get(chId);

  // A. From primary seen
  if (sPrimary[chId] && Array.isArray(sPrimary[chId].ids)) {
    sPrimary[chId].ids.forEach(id => {
      if (isValidVideoId(id)) ids.add(id);
    });
  }

  // B. From fallback seen
  if (sFallback[chId] && Array.isArray(sFallback[chId].ids)) {
    sFallback[chId].ids.forEach(id => {
      if (isValidVideoId(id)) ids.add(id);
    });
  }

  // C. From workspaces
  workspaces.forEach(w => {
    if ((w.channelId === chId || (chMeta && w.channelName === chMeta.name)) && isValidVideoId(w.video_id)) {
      ids.add(w.video_id);
    }
  });

  // D. From disk media folders
  if (chMeta && chMeta.name) {
    const chMedia = path.join(mediaDir, chMeta.name);
    if (fs.existsSync(chMedia)) {
      ['downloads', 'thumbnails'].forEach(sub => {
        const p = path.join(chMedia, sub);
        if (fs.existsSync(p)) {
          try {
            fs.readdirSync(p).forEach(file => {
              const m = file.match(/^([A-Za-z0-9_-]{11})/);
              if (m && isValidVideoId(m[1])) {
                if (!ids.has(m[1])) recoveredFromDisk++;
                ids.add(m[1]);
              }
            });
          } catch (e) {}
        }
      });
    }
  }

  // E. Distribute orphaned valid IDs from key "" if they match known channel video
  if (sPrimary[''] && Array.isArray(sPrimary[''].ids)) {
    sPrimary[''].ids.forEach(id => {
      if (isValidVideoId(id)) {
        // If workspace associated with this channel matches id, claim it
        const matchesWs = workspaces.some(w => w.video_id === id && (w.channelId === chId || (chMeta && w.channelName === chMeta.name)));
        if (matchesWs) ids.add(id);
      }
    });
  }
  if (sFallback[''] && Array.isArray(sFallback[''].ids)) {
    sFallback[''].ids.forEach(id => {
      if (isValidVideoId(id)) {
        const matchesWs = workspaces.some(w => w.video_id === id && (w.channelId === chId || (chMeta && w.channelName === chMeta.name)));
        if (matchesWs) ids.add(id);
      }
    });
  }

  consolidatedChannels[chId] = {
    ids: Array.from(ids),
    expiresAt: Math.floor(Date.now() / 1000) + 86400 * 30 // 30 days window
  };

  totalValidSeen += ids.size;
}

const finalSeenData = {
  channels: consolidatedChannels
};

console.log(`-> Channels consolidated: ${Object.keys(consolidatedChannels).length}`);
console.log(`-> Total active valid seen IDs: ${totalValidSeen}`);
console.log(`-> Additional IDs recovered from disk/workspaces: ${recoveredFromDisk}`);

// 5. Mirror to all unified targets
const targetSeenDirs = [
  primarySeenFile,
  fallbackSeenFile,
  path.join(baseDir, 'HyperClip-Data', '.hyperclip', 'channels', 'seen.json'),
  path.join(baseDir, 'app', 'data', '.hyperclip', 'channels', 'seen.json'),
  path.join(process.env.APPDATA || '', 'HyperClip', '.hyperclip', 'channels', 'seen.json')
];

targetSeenDirs.forEach(td => {
  try {
    if (!td || td.startsWith('\\')) return;
    const p = path.dirname(td);
    if (!fs.existsSync(p)) fs.mkdirSync(p, { recursive: true });
    // Write backup if exists
    if (fs.existsSync(td)) {
      fs.copyFileSync(td, td + '.bak');
    }
    fs.writeFileSync(td, JSON.stringify(finalSeenData, null, 2), 'utf8');
    console.log(`-> Mirrored sanitized seen.json -> ${td}`);
  } catch (e) {
    console.warn(`Could not write to ${td}: ${e.message}`);
  }
});

// 6. Sanitize history.json (Remove or skip obsolete waiting items)
const historyFiles = [
  path.join(baseDir, 'HyperClip-TestCustomer-20260616-224538', 'HyperClip-Data', 'history.json'),
  path.join(baseDir, 'HyperClip-TestCustomer-20260616-224538', 'app', 'data', 'history.json'),
  path.join(baseDir, 'app', 'data', 'history.json')
];

historyFiles.forEach(hf => {
  if (fs.existsSync(hf)) {
    try {
      const hData = JSON.parse(fs.readFileSync(hf, 'utf8'));
      let skippedCount = 0;
      if (Array.isArray(hData.entries)) {
        hData.entries.forEach(e => {
          // If video is waiting but older than 24h, mark as skipped so it doesn't trigger rogue downloads
          if (e.status === 'waiting' && (e.latencyMs > 86400000 || (Date.now() - e.publishedAt > 86400000 * 2))) {
            e.status = 'skipped';
            e.error = 'Bỏ qua video cũ phát hiện trước đó';
            skippedCount++;
          }
        });
        fs.copyFileSync(hf, hf + '.bak');
        fs.writeFileSync(hf, JSON.stringify(hData, null, 2), 'utf8');
        console.log(`-> Sanitized history.json (${hf}): marked ${skippedCount} stale waiting entries as skipped.`);
      }
    } catch (e) {
      console.warn(`Could not sanitize ${hf}: ${e.message}`);
    }
  }
});

console.log('=== Step 3 Complete: Seen & History successfully consolidated and unified! ===\n');
