/* Đọc file template Seller Hub (.xlsx) ngay trên trình duyệt, không cần thư viện. */
const TemplateReader = (function () {

  const MAX_PART_BYTES = 64 * 1024 * 1024;
  const MAX_FREE_VALUES = 100;
  const USAGE = { REQUIRED: 'REQUIRED', PREFERRED: 'RECOMMENDED' };

  /* ---------- zip ---------- */

  function zipEntries(buffer) {
    const view = new DataView(buffer);
    let end = buffer.byteLength - 22;
    while (end >= 0 && view.getUint32(end, true) !== 0x06054b50) end--;
    if (end < 0) throw new Error('not_xlsx');
    const count = view.getUint16(end + 10, true);
    let at = view.getUint32(end + 16, true);
    const entries = new Map();
    const decoder = new TextDecoder();
    for (let i = 0; i < count; i++) {
      if (view.getUint32(at, true) !== 0x02014b50) throw new Error('not_xlsx');
      const nameLength = view.getUint16(at + 28, true);
      entries.set(decoder.decode(new Uint8Array(buffer, at + 46, nameLength)), {
        method: view.getUint16(at + 10, true),
        packed: view.getUint32(at + 20, true),
        size: view.getUint32(at + 24, true),
        offset: view.getUint32(at + 42, true),
      });
      at += 46 + nameLength + view.getUint16(at + 30, true) + view.getUint16(at + 32, true);
    }
    return entries;
  }

  async function readPart(buffer, entries, name) {
    const entry = entries.get(name);
    if (!entry) return null;
    if (entry.size > MAX_PART_BYTES) throw new Error('too_large');
    const view = new DataView(buffer);
    const start = entry.offset + 30 + view.getUint16(entry.offset + 26, true) + view.getUint16(entry.offset + 28, true);
    const bytes = new Uint8Array(buffer, start, entry.packed);
    if (entry.method === 0) return new TextDecoder().decode(bytes);
    if (entry.method !== 8) throw new Error('not_xlsx');
    const stream = new Blob([bytes]).stream().pipeThrough(new DecompressionStream('deflate-raw'));
    return new Response(stream).text();
  }

  /* ---------- worksheet xml ---------- */

  const ENTITIES = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'" };
  function unescapeXml(s) {
    return String(s).replace(/&(amp|lt|gt|quot|apos|#\d+|#x[0-9a-f]+);/gi, (m, code) => {
      if (code[0] !== '#') return ENTITIES[code.toLowerCase()];
      return String.fromCodePoint(code[1].toLowerCase() === 'x' ? parseInt(code.slice(2), 16) : Number(code.slice(1)));
    });
  }

  function textRuns(xml) {
    let out = '';
    const re = /<t(?:\s[^>]*)?>([^<]*)<\/t>/g;
    let m;
    while ((m = re.exec(xml))) out += m[1];
    return unescapeXml(out);
  }

  function sharedStrings(xml) {
    if (!xml) return [];
    const out = [];
    const re = /<si>([\s\S]*?)<\/si>|<si\/>/g;
    let m;
    while ((m = re.exec(xml))) out.push(m[1] ? textRuns(m[1]) : '');
    return out;
  }

  function columnIndex(letters) {
    let n = 0;
    for (const c of letters) n = n * 26 + c.charCodeAt(0) - 64;
    return n - 1;
  }

  function attribute(tag, name) {
    const m = tag.match(new RegExp(`\\s${name}="([^"]*)"`));
    return m ? unescapeXml(m[1]) : null;
  }

  // Calls visit(rowNumber, cells) per row; visit returns true to stop early on huge sheets.
  function eachRow(xml, strings, visit) {
    const rowRe = /<row\s[^>]*?r="(\d+)"[^>]*?(?:\/>|>([\s\S]*?)<\/row>)/g;
    const cellRe = /<c\s([^>]*?)(?:\/>|>([\s\S]*?)<\/c>)/g;
    let row;
    while ((row = rowRe.exec(xml))) {
      const cells = {};
      if (row[2]) {
        let cell;
        cellRe.lastIndex = 0;
        while ((cell = cellRe.exec(row[2]))) {
          if (!cell[2]) continue;
          const ref = cell[1].match(/r="([A-Z]+)\d+"/);
          const type = attribute(` ${cell[1]}`, 't');
          const v = cell[2].match(/<v>([^<]*)<\/v>/);
          let value = null;
          if (type === 's' && v) value = strings[Number(v[1])];
          else if (type === 'inlineStr') value = textRuns(cell[2]);
          else if (v) value = unescapeXml(v[1]);
          if (ref && value !== null && value !== '') cells[columnIndex(ref[1])] = value;
        }
      }
      if (visit(Number(row[1]), cells)) return;
    }
  }

  function rowValues(cells, from, to) {
    const out = [];
    Object.keys(cells).map(Number).sort((a, b) => a - b).forEach((c) => {
      if (c >= from && (to === undefined || c <= to)) out.push(cells[c]);
    });
    return out;
  }

  function unique(values) {
    return Array.from(new Set(values));
  }

  /* ---------- template parts ---------- */

  async function sheetsOf(buffer, entries) {
    const workbook = await readPart(buffer, entries, 'xl/workbook.xml');
    const rels = await readPart(buffer, entries, 'xl/_rels/workbook.xml.rels');
    if (!workbook || !rels) throw new Error('not_xlsx');
    const targets = {};
    (rels.match(/<Relationship\s[^>]*>/g) || []).forEach((tag) => { targets[attribute(tag, 'Id')] = attribute(tag, 'Target'); });
    const sheets = {};
    (workbook.match(/<sheet\s[^>]*>/g) || []).forEach((tag) => {
      const target = (targets[attribute(tag, 'r:id')] || '').replace(/^\//, '');
      sheets[attribute(tag, 'name')] = target.startsWith('xl/') ? target : `xl/${target}`;
    });
    const ranges = {};
    const nameRe = /<definedName\s[^>]*name="([^"]+)"[^>]*>([^<]*)<\/definedName>/g;
    let m;
    while ((m = nameRe.exec(workbook))) ranges[m[1]] = unescapeXml(m[2]);
    return { sheets, ranges };
  }

  // "Custom values are not allowed" is how the template marks a closed list.
  function closedColumns(xml) {
    const closed = new Set();
    const start = xml.indexOf('<dataValidations');
    if (start < 0) return closed;
    const tags = xml.slice(start).match(/<dataValidation\s[^>]*>/g) || [];
    tags.forEach((tag) => {
      if (!/Custom values are not allowed/i.test(attribute(tag, 'error') || '')) return;
      const m = (attribute(tag, 'sqref') || '').match(/^([A-Z]+)\d/);
      if (m) closed.add(columnIndex(m[1]));
    });
    return closed;
  }

  // Reads a listing tab: its columns, which item specifics are closed, and any preset category.
  function readListingTab(xml, strings) {
    let headers = null;
    let categoryId = null;
    let headerIndexes = null;
    eachRow(xml, strings, (rowNumber, cells) => {
      if (!headers) {
        if (String(cells[0] || '').startsWith('*Action')) {
          headerIndexes = cells;
          headers = rowValues(cells, 0);
        }
        return rowNumber > 20;
      }
      const id = String(cells[2] || '').replace(/\.0$/, '');
      if (/^[1-9]\d*$/.test(id)) categoryId = id;
      return true;
    });
    if (!headers) return null;
    const closed = new Set();
    closedColumns(xml).forEach((column) => {
      const name = headerIndexes[column];
      if (name && /^C:/i.test(name)) closed.add(name.slice(2).trim());
    });
    return { headers: headers.map((x) => String(x).trim()), categoryId, closed };
  }

  function readPolicies(xml, strings) {
    const policies = { shipping: [], returns: [], payment: [] };
    const clean = (s) => String(s).replace(/\s+-\s+\(ID:\s*\d+\)\s*$/, '').trim();
    eachRow(xml, strings, (rowNumber, cells) => {
      if (rowNumber === 1) return false;
      if (cells[0]) policies.shipping.push(clean(cells[0]));
      if (cells[1]) policies.returns.push(clean(cells[1]));
      if (cells[2]) policies.payment.push(clean(cells[2]));
      return false;
    });
    return policies;
  }

  // One aspect's sizes per size type sit side by side on one row, named _<category>_CSize_<type>.
  function sizeRanges(ranges, categoryId) {
    const out = {};
    const prefix = `_${categoryId}_CSize_`;
    Object.keys(ranges).forEach((name) => {
      if (!name.startsWith(prefix)) return;
      const m = ranges[name].match(/\$([A-Z]+)\$(\d+):\$([A-Z]+)\$(\d+)/);
      if (m) out[name.slice(prefix.length)] = { from: columnIndex(m[1]), to: columnIndex(m[3]), row: Number(m[2]) };
    });
    return out;
  }

  function readAspects(xml, strings, ranges, closedFor) {
    const byCategory = {};
    const rows = new Map();
    eachRow(xml, strings, (rowNumber, cells) => { rows.set(rowNumber, cells); return false; });
    rows.forEach((cells, rowNumber) => {
      const categoryId = String(cells[0] || '');
      const name = String(cells[1] || '');
      if (!/^\d+$/.test(categoryId) || !/^C:/i.test(name)) return;
      const label = name.slice(2).trim();
      const level = String(cells[4] || '').toUpperCase();
      const closed = closedFor(categoryId).has(label);
      let values = rowValues(cells, 5);
      if (label.toLowerCase() === 'brand') values = [];
      const def = {
        name: label,
        required: level === 'REQUIRED',
        usage: USAGE[level] || 'OPTIONAL',
        mode: closed ? 'SELECTION_ONLY' : 'FREE_TEXT',
        variation: false,
        values: closed ? unique(values) : unique(values).slice(0, MAX_FREE_VALUES),
      };
      if (label.toLowerCase() === 'size') {
        const parts = sizeRanges(ranges, categoryId);
        const sizesByType = {};
        Object.keys(parts).forEach((type) => {
          if (parts[type].row === rowNumber) sizesByType[type] = unique(rowValues(cells, parts[type].from, parts[type].to));
        });
        if (Object.keys(sizesByType).length) def.sizesByType = sizesByType;
      }
      (byCategory[categoryId] = byCategory[categoryId] || []).push(def);
    });
    return byCategory;
  }

  /* ---------- entry point ---------- */

  async function readTemplate(buffer, filename) {
    let entries;
    try {
      entries = zipEntries(buffer);
    } catch (e) {
      return { error: 'File này không đọc được như file Excel. Hãy dùng đúng file .xlsx tải từ Seller Hub.' };
    }
    try {
      const { sheets, ranges } = await sheetsOf(buffer, entries);
      if (!sheets.Categories || !sheets.Aspects) {
        return { error: 'File này không phải template danh mục của eBay. Hãy tải bằng nút Download template trong Seller Hub.' };
      }
      const read = (name) => readPart(buffer, entries, sheets[name]);
      const strings = sharedStrings(await readPart(buffer, entries, 'xl/sharedStrings.xml'));

      const tabNames = Object.keys(sheets).filter((n) => n.startsWith('Cat-'));
      if (!tabNames.length && sheets.Listings) tabNames.push('Listings');
      const tabs = [];
      for (const name of tabNames) {
        const tab = readListingTab(await read(name), strings);
        if (tab) tabs.push(tab);
      }
      if (!tabs.length) return { error: 'Không thấy dòng tiêu đề Action(...) trong template này.' };

      const headers = [];
      const seen = new Set();
      tabs.forEach((tab) => tab.headers.forEach((x) => {
        const key = x.toLowerCase();
        if (!seen.has(key)) { seen.add(key); headers.push(x); }
      }));

      const unionClosed = new Set();
      tabs.forEach((tab) => tab.closed.forEach((x) => unionClosed.add(x)));
      const closedFor = (categoryId) => {
        const own = tabs.find((tab) => tab.categoryId === categoryId);
        return own ? own.closed : unionClosed;
      };
      const aspects = readAspects(await read('Aspects'), strings, ranges, closedFor);

      const categories = {};
      eachRow(await read('Categories'), strings, (rowNumber, cells) => {
        const id = String(cells[1] || '');
        if (rowNumber > 1 && /^\d+$/.test(id)) {
          categories[id] = { id, path: String(cells[0] || '').trim(), aspects: aspects[id] || [] };
        }
        return false;
      });
      if (!Object.keys(categories).length) return { error: 'Template này không có danh mục nào.' };

      return {
        fragment: {
          name: String(filename || 'template.xlsx'),
          headers,
          categories,
          policies: sheets.BusinessPolicy ? readPolicies(await read('BusinessPolicy'), strings) : null,
        },
      };
    } catch (e) {
      return { error: e.message === 'too_large' ? 'File template quá lớn.' : 'Không đọc được nội dung template. Thử tải lại file từ Seller Hub.' };
    }
  }

  return { readTemplate };
})();

export default TemplateReader;
