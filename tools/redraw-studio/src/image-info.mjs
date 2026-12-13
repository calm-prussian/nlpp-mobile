/**
 * Zero-dependency binary image header inspector (PNG / JPEG / WebP).
 * Extracts exact width, height, format, and alpha channel presence directly from file bytes.
 */
import fs from 'node:fs';

const PNG_SIG = Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);

export function sniffBufferFormat(buf) {
  if (!buf || buf.length < 12) return null;
  if (buf.subarray(0, 8).equals(PNG_SIG)) return 'png';
  if (buf[0] === 0xff && buf[1] === 0xd8 && buf[2] === 0xff) return 'jpg';
  if (buf.subarray(0, 4).toString('ascii') === 'RIFF' && buf.subarray(8, 12).toString('ascii') === 'WEBP') {
    return 'webp';
  }
  return null;
}

function parsePng(buf) {
  if (buf.length < 29 || !buf.subarray(0, 8).equals(PNG_SIG)) return null;
  if (buf.subarray(12, 16).toString('ascii') !== 'IHDR') return null;
  const width = buf.readUInt32BE(16);
  const height = buf.readUInt32BE(20);
  const colorType = buf[25];
  // Color types 4 (Grayscale+Alpha) and 6 (RGBA) carry full alpha channels.
  let hasAlpha = colorType === 4 || colorType === 6;
  if (!hasAlpha) {
    // Check for palette/simple transparency (tRNS chunk) before IDAT
    let offset = 8;
    while (offset + 8 <= buf.length) {
      const chunkLen = buf.readUInt32BE(offset);
      const chunkType = buf.subarray(offset + 4, offset + 8).toString('ascii');
      if (chunkType === 'tRNS') {
        hasAlpha = true;
        break;
      }
      if (chunkType === 'IDAT' || chunkType === 'IEND') break;
      offset += 12 + chunkLen;
    }
  }
  return { format: 'png', width, height, hasAlpha };
}

function parseJpeg(buf) {
  if (buf.length < 4 || buf[0] !== 0xff || buf[1] !== 0xd8) return null;
  let offset = 2;
  while (offset + 4 <= buf.length) {
    if (buf[offset] !== 0xff) {
      offset += 1;
      continue;
    }
    while (offset < buf.length && buf[offset] === 0xff) offset += 1;
    if (offset >= buf.length) break;
    const marker = buf[offset];
    offset += 1;
    if (marker === 0xd8 || marker === 0xd9 || marker === 0x01 || (marker >= 0xd0 && marker <= 0xd7)) {
      continue;
    }
    if (offset + 2 > buf.length) break;
    const segLen = buf.readUInt16BE(offset);
    if (segLen < 2 || offset + segLen > buf.length) break;
    // SOF0..SOF3, SOF5..SOF7, SOF9..SOF11, SOF13..SOF15
    const isSof =
      (marker >= 0xc0 && marker <= 0xc3) ||
      (marker >= 0xc5 && marker <= 0xc7) ||
      (marker >= 0xc9 && marker <= 0xcb) ||
      (marker >= 0xcd && marker <= 0xcf);
    if (isSof && segLen >= 7) {
      const height = buf.readUInt16BE(offset + 3);
      const width = buf.readUInt16BE(offset + 5);
      return { format: 'jpg', width, height, hasAlpha: false };
    }
    offset += segLen;
  }
  return null;
}

function parseWebp(buf) {
  if (buf.length < 30 || buf.subarray(0, 4).toString('ascii') !== 'RIFF' || buf.subarray(8, 12).toString('ascii') !== 'WEBP') {
    return null;
  }
  const chunk = buf.subarray(12, 16).toString('ascii');
  if (chunk === 'VP8X' && buf.length >= 30) {
    const flags = buf[20];
    const hasAlpha = Boolean(flags & 0x10);
    const width = 1 + (buf[24] | (buf[25] << 8) | (buf[26] << 16));
    const height = 1 + (buf[27] | (buf[28] << 8) | (buf[29] << 16));
    return { format: 'webp', width, height, hasAlpha };
  }
  if (chunk === 'VP8 ' && buf.length >= 30) {
    const width = buf.readUInt16LE(26) & 0x3fff;
    const height = buf.readUInt16LE(28) & 0x3fff;
    return { format: 'webp', width, height, hasAlpha: false };
  }
  if (chunk === 'VP8L' && buf.length >= 25) {
    const bits = buf.readUInt32LE(21);
    const width = (bits & 0x3fff) + 1;
    const height = ((bits >> 14) & 0x3fff) + 1;
    const hasAlpha = Boolean((bits >> 28) & 1);
    return { format: 'webp', width, height, hasAlpha };
  }
  return null;
}

export function inspectImageBuffer(buf) {
  const fmt = sniffBufferFormat(buf);
  if (fmt === 'png') return parsePng(buf);
  if (fmt === 'jpg') return parseJpeg(buf);
  if (fmt === 'webp') return parseWebp(buf);
  return null;
}

export function inspectImageFile(filePath) {
  const stat = fs.statSync(filePath);
  if (!stat.isFile() || stat.size <= 0) return null;
  // Read first 64 KiB (more than enough for PNG IHDR/tRNS, JPEG EXIF+SOF, and WebP header)
  const fd = fs.openSync(filePath, 'r');
  try {
    const len = Math.min(stat.size, 65536);
    const buf = Buffer.allocUnsafe(len);
    fs.readSync(fd, buf, 0, len, 0);
    let info = inspectImageBuffer(buf);
    if (!info && stat.size > len) {
      // Fallback for JPEGs with very large EXIF/ICC profiles (> 64 KiB)
      info = inspectImageBuffer(fs.readFileSync(filePath));
    }
    return info ? { ...info, bytes: stat.size } : null;
  } finally {
    fs.closeSync(fd);
  }
}
