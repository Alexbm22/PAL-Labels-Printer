'use strict';

// Reads the file attached in the settings (settings.js): the article list of S2S, as an Excel workbook (.xlsx) or a CSV. A workbook
// is a zip archive with XML files, which the browser opens without a library.
const MAX_FILE_BYTES = 20 * 1024 * 1024; // 17,000 articles take 1.3 MB
const SHEET_PART_LENGTH = 500000;

// The fields of an article and the titles of their columns, which are in the first row of the file, in any order.
const COLUMNS = {
  code: 'Cod produs', name: 'Denumire produs', type: 'Tip produs', category: 'Categorie', stock: 'Stoc implicit', vat: 'TVA',
  unit: 'Unitate', gross: 'Brut articol', inventoryValue: 'Val. inventar', net: 'Net articol', barcode: 'Cod de bare',
};
const NUMBER_FIELDS = ['stock', 'vat', 'gross', 'inventoryValue', 'net'];

/** Why a file was refused, in a message for the user. */
class FileError extends Error {}

/** The files of a zip archive by path, each as a function that gives its text. */
function zipFiles(buffer) {
  const view = new DataView(buffer);
  const u16 = at => view.getUint16(at, true);
  const u32 = at => view.getUint32(at, true);
  let end = buffer.byteLength - 22; // the last record, which says where the list of files is
  while (u32(end) !== 0x06054B50)
    end--;
  const files = new Map();
  for (let left = u16(end + 10), at = u32(end + 16); left > 0; left--) {
    const [method, size, pathSize, start] = [u16(at + 10), u32(at + 20), u16(at + 28), u32(at + 42)];
    files.set(new TextDecoder().decode(new Uint8Array(buffer, at + 46, pathSize)), () => {
      const stored = new Blob([new Uint8Array(buffer, start + 30 + u16(start + 26) + u16(start + 28), size)]).stream();
      return new Response(method ? stored.pipeThrough(new DecompressionStream('deflate-raw')) : stored).text();
    });
    at += 46 + pathSize + u16(at + 30) + u16(at + 32);
  }
  return files;
}

/** The number of a cell's column, from 0: 2 for "C7". */
const columnOf = cell => [...cell.match(/^[A-Z]+/)[0]].reduce((column, letter) => column * 26 + letter.charCodeAt() - 64, 0) - 1;

/** The document in an XML text. The browser would give what it understands of a damaged one. */
function parseXml(text) {
  const xml = new DOMParser().parseFromString(text, 'application/xml');
  if (xml.querySelector('parsererror'))
    throw new TypeError('Damaged XML');
  return xml;
}

/** The rows of the first sheet of a workbook: texts, numbers, and nothing for an empty cell. */
async function excelRows(buffer) {
  const files = zipFiles(buffer);
  const all = (node, name) => [...node.getElementsByTagNameNS('*', name)];
  const read = async (path, name) => all(parseXml(await files.get(path)()), name);
  // The files that a file refers to. Every program that writes workbooks names them its own way.
  const linksOf = async path => (await read(path.replace(/[^/]*$/, '_rels/$&.rels'), 'Relationship')).map(link => ({
    id: link.getAttribute('Id'),
    kind: link.getAttribute('Type').split('/').at(-1),
    path: new URL(link.getAttribute('Target'), `file:///${path}`).pathname.slice(1),
  }));

  const workbook = (await linksOf('')).find(link => link.kind === 'officeDocument').path;
  const links = await linksOf(workbook);
  const [firstSheet] = await read(workbook, 'sheet');
  const sheetId = [...firstSheet.attributes].find(attribute => attribute.localName === 'id').value;
  const shared = links.find(link => link.kind === 'sharedStrings');
  const texts = shared ? (await read(shared.path, 'si')).map(item => item.textContent) : [];

  // The sheet is parsed in parts of whole rows, with a break after each: at once, 17,000 articles stop the panel for a second.
  const sheet = await files.get(links.find(link => link.id === sheetId).path)();
  const [root, prefix] = sheet.match(/<([\w.-]+:)?worksheet\b[^>]*>/).map(text => text ?? '');
  const rowEnd = `</${prefix}row>`;
  const last = sheet.lastIndexOf(rowEnd) + rowEnd.length;
  const rows = [];
  for (let from = sheet.indexOf(`<${prefix}row`), to; from < last; from = to) {
    const cut = sheet.indexOf(rowEnd, from + SHEET_PART_LENGTH);
    to = cut < 0 ? last : cut + rowEnd.length;
    for (const row of all(parseXml(`${root}${sheet.slice(from, to)}</${prefix}worksheet>`), 'row')) {
      const cells = rows[row.getAttribute('r') - 1] = [];
      for (const cell of row.children) {
        const type = cell.getAttribute('t') ?? 'n';
        const value = cell.lastElementChild?.textContent; // <v>, which is after the formula, or <is>, a text kept in the cell
        cells[columnOf(cell.getAttribute('r'))] = !value ? undefined
          : type === 's' ? texts[value] : type === 'n' ? Number(value) : value;
      }
    }
    await new Promise(resolve => setTimeout(resolve));
  }
  return rows;
}

/** The rows of a CSV, split at the separator that the first row has the most of. */
function csvRows(text) {
  const [titles] = text.split('\n', 1);
  const [separator] = [',', ';', '\t'].sort((a, b) => titles.split(b).length - titles.split(a).length);
  const value = new RegExp(`(?:"((?:[^"]|"")*)"|([^${separator}\r\n]*))(${separator}|\r?\n|$)`, 'g');
  const rows = [[]];
  for (const [, quoted, plain, end] of text.matchAll(value)) {
    rows.at(-1).push(quoted?.replaceAll('""', '"') ?? plain);
    if (end !== separator)
      rows.push([]);
  }
  return { rows, separator };
}

/** The text of a CSV: UTF-8 or, as Excel's plain "CSV" is saved, the code page of Windows. */
function csvText(buffer) {
  try {
    return new TextDecoder('utf-8', { fatal: true }).decode(buffer);
  } catch {
    return new TextDecoder('windows-1252').decode(buffer);
  }
}

/**
 * The decimal sign of the numbers in a file, "," or ".": a sign for thousands always has three digits after it, so the first
 * number with fewer or more shows which one it is. `usual` when there is no such number.
 */
const decimalSign = (texts, usual) => texts.map(text => text.match(/([.,])(?:\d\d?|\d{4,})%?\s*$/)?.[1]).find(Boolean) ?? usual;

/** The number in a text such as "1.234,50" or "21%" (0.21), or NaN. */
function toNumber(text, decimal) {
  const thousands = decimal === ',' ? '.' : ',';
  const number = text.replace(/\s/g, '');
  if (!new RegExp(`^-?(\\d+|\\d{1,3}([${thousands}]\\d{3})+)([${decimal}]\\d+)?%?$`).test(number))
    return NaN;
  const value = Number(number.replaceAll(thousands, '').replace(decimal, '.').replace('%', ''));
  return number.endsWith('%') ? value / 100 : value;
}

/** The articles in the rows of a file. FileError when a column is missing or a value cannot be right. */
function articlesIn([titles = [], ...rows], usualSign) {
  const plain = value => String(value ?? '').trim();
  const isTitle = (value, title) => plain(value).toLowerCase() === title.toLowerCase();
  const places = Object.entries(COLUMNS).map(([field, title]) => [field, titles.findIndex(value => isTitle(value, title))]);
  const missing = places.filter(([, place]) => place < 0).map(([field]) => COLUMNS[field]);
  if (missing.length)
    throw new FileError(`Din primul rând lipsesc coloanele: ${missing.join(', ')}.`);

  const filled = rows.map((row = [], i) => ({ row, number: i + 2 }))
    .filter(({ row }) => places.some(([, place]) => plain(row[place])));
  if (!filled.length)
    throw new FileError('Nu are niciun articol sub numele coloanelor.');
  const numberPlaces = places.filter(([field]) => NUMBER_FIELDS.includes(field)).map(([, place]) => place);
  const written = filled.flatMap(({ row }) => numberPlaces.map(place => row[place])).filter(value => typeof value === 'string');
  const sign = decimalSign(written, usualSign);

  return filled.map(({ row, number }) => Object.fromEntries(places.map(([field, place]) => {
    const text = plain(row[place]);
    const refuse = reason => { throw new FileError(`Rândul ${number}, coloana ${COLUMNS[field]}: ${reason}`); };
    if (NUMBER_FIELDS.includes(field)) {
      const value = typeof row[place] === 'number' ? row[place] : text ? toNumber(text, sign) : null;
      if (Number.isNaN(value))
        refuse(`„${text}” nu este un număr.`);
      return [field, value];
    }
    if (field === 'code' && !text)
      refuse('lipsește codul.');
    // What Excel leaves of a long code when it opens a CSV and saves it again.
    if ((field === 'code' || field === 'barcode') && /^\d([.,]\d+)?E\+\d+$/i.test(text))
      refuse(`„${text}” nu este codul întreg, l-a scurtat Excel. Pornește din nou de la fișierul .xlsx.`);
    return [field, text];
  })));
}

/** The articles in an attached file: { code, name, stock, ... } with the fields of COLUMNS. A number that is missing is null. */
async function readArticles(file) {
  if (file.size > MAX_FILE_BYTES)
    throw new FileError('Este prea mare (peste 20 MB).');
  const buffer = await file.arrayBuffer();
  const signature = buffer.byteLength < 4 ? 0 : new DataView(buffer).getUint32(0);
  if (signature === 0xD0CF11E0)
    throw new FileError('Este un Excel vechi (.xls) sau are parolă. Salvează-l din Excel ca .xlsx, fără parolă.');
  if (signature === 0x504B0304)
    return articlesIn(await excelRows(buffer), '.');
  const { rows, separator } = csvRows(csvText(buffer));
  return articlesIn(rows, separator === ';' ? ',' : '.');
}

{
  const titles = Object.values(COLUMNS).join(';');
  const read = (...lines) => articlesIn(csvRows([titles, ...lines].join('\r\n')).rows, ',');
  const [first, second] = read('A1;"CUREA 1/2"" ; B";Marfa;FILTRE;1.234,000;21%;Bucata;30,00;12,3450;23,4567;0012',
    ';;;;;;;;;;', 'B2;;;;;;;;;;');
  console.assert(first.name === 'CUREA 1/2" ; B' && first.stock === 1234 && first.vat === 0.21 && first.inventoryValue === 12.345
    && first.barcode === '0012' && second.code === 'B2' && second.stock === null, 'CSV', first, second);
  console.assert(toNumber('1,234.5', '.') === 1234.5 && toNumber('-2', '.') === -2
    && ['23,4567', '1,23,456', 'x'].every(text => Number.isNaN(toNumber(text, '.'))), 'number');
  console.assert(decimalSign(['6,000', '20'], '.') === '.' && decimalSign(['6,000', '20,00'], '.') === ',', 'decimal sign');
  console.assert(columnOf('C7') === 2 && columnOf('AB12') === 27, 'column');
}
