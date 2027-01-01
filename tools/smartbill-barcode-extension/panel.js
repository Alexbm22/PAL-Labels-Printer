'use strict';

// The side panel: for a typed or scanned code, shows the products that have it in SmartBill, all their codes, and what each
// supplier has for those codes (kramp.js, granit.js). SmartBill's products come from PAL Labels Printer on the same computer.
// The panel keeps a copy of them, so it also works while the app is closed.
const PRODUCTS_URL = 'http://localhost:47391/products'; // the same as in Printing/ExportListener.cs
const TIMEOUT_MS = 5000;
const MAX_CODES = 10; // a word such as SKF belongs to dozens of products; their codes would be as many requests to every supplier
const RECENT_MS = 10 * 60 * 1000;
const SUPPLIERS = [KRAMP, GRANIT];

const STATUS = {
  info: { glyph: '\uE946', color: '#5C6370' },
  ok: { glyph: '\uE930', color: '#1E7B34' },
  warning: { glyph: '\uE7BA', color: '#8A5300' },
  error: { glyph: '\uE783', color: '#B60E17' },
};

/** The codes of a product to search: all, or without the last one (Cod de bare) unless it is the only one. */
const searchedCodes = (codes, excludeBarcode) => excludeBarcode && codes.length > 1 ? codes.slice(0, -1) : codes;

/**
 * { found, codes }: the products that have the typed code, whichever of their codes it is, and every code to search, once
 * each. Of several typed codes, a product must have all. When no product has it, only the typed text is searched.
 */
function find(typed, products, excludeBarcode) {
  const wanted = typed.toLowerCase().split(/[\s,]+/).filter(Boolean);
  const found = products.filter(product => {
    const codes = product.codes.map(code => code.toLowerCase());
    return wanted.every(code => codes.includes(code));
  });
  const codes = found.length ? found.flatMap(product => searchedCodes(product.codes, excludeBarcode)) : [typed];
  return { found, codes: [...new Map(codes.map(code => [code.toLowerCase(), code])).values()] };
}

{
  const products = [{ codes: ['A1', 'B2', '2900000'] }, { codes: ['b2', 'C3', '2900001'] }, { codes: ['D4'] }];
  const check = (typed, exclude, count, codes) => {
    const result = find(typed, products, exclude);
    console.assert(result.found.length === count && result.codes.join() === codes, typed, result);
  };
  check('a1', false, 1, 'A1,B2,2900000');
  check('2900000', true, 1, 'A1,B2');
  check('B2', true, 2, 'A1,b2,C3');
  check('B2, c3', true, 1, 'b2,C3');
  check('D4', true, 1, 'D4');
  check('A', true, 0, 'A');
}

const form = document.querySelector('form');
const input = document.getElementById('code');
const exclude = document.getElementById('exclude');
const source = document.getElementById('source');
const results = document.getElementById('results');
const suppliers = document.getElementById('suppliers');

let catalog = JSON.parse(localStorage.getItem('catalog')); // { syncedAt, products: [{ name, codes }] }, null before the first copy
let problem = ''; // why the app did not give the products at the last try
let typed = '';
let searched = ''; // the codes of the last search at the suppliers
let searches = 0;
const recent = new Map(); // supplier and code: { time, answer }

/** Takes the products from the app again; the copy stays when the app is closed. */
async function refresh() {
  let fresh = null;
  try {
    const response = await fetch(PRODUCTS_URL, { method: 'POST', signal: AbortSignal.timeout(TIMEOUT_MS) });
    const text = await response.text();
    if (response.ok)
      fresh = text;
    problem = response.ok ? '' : text || `PAL Labels Printer nu a trimis produsele (eroare HTTP ${response.status}).`;
  } catch (error) {
    // Not a warning: the browser lists those as errors of the extension, and a closed app is a normal case.
    console.info('No products from PAL Labels Printer', error);
    problem = error.name === 'TimeoutError' ? 'PAL Labels Printer nu a răspuns.' : 'PAL Labels Printer este închis pe acest calculator.';
  }
  if (fresh && fresh !== localStorage.getItem('catalog')) {
    catalog = JSON.parse(fresh);
    localStorage.setItem('catalog', fresh);
  }
  show();
}

function element(tag, ...content) {
  const created = document.createElement(tag);
  created.append(...content);
  return created;
}

function statusLine({ glyph, color }, text) {
  const icon = element('i', glyph);
  icon.style.color = color;
  icon.ariaHidden = 'true';
  const line = element('div', icon, element('span', text));
  line.className = 'status';
  return line;
}

function productItem({ name, codes }) {
  const item = element('li', element('b', name), element('small', 'Cod produs: ' + (codes.slice(0, -1).join(' ') || codes[0])));
  if (codes.length > 1)
    item.append(element('small', `Cod de bare: ${codes.at(-1)}${exclude.checked ? ' (exclus)' : ''}`));
  return item;
}

function link(text, url) {
  const created = element('a', text);
  created.href = url;
  created.target = '_blank';
  return created;
}

/** The price a signed-in customer pays, as the supplier gives it. */
function priceLine({ price }, supplier, signedIn) {
  if (price?.value > 0)
    return element('strong', `${supplier.priceLabel}: ${price.value.toLocaleString('ro-RO', { style: 'currency', currency: price.currency })}`);
  return element('small', signedIn ? `${supplier.name} nu arată un preț pentru contul tău.` : `Preț: doar după conectarea pe ${supplier.name}.`);
}

/** Asks for all the codes of a product when it is clicked. */
function moreCodesButton(product, redraw) {
  const icon = element('i', '\uE890');
  icon.ariaHidden = 'true';
  const button = element('button', icon, 'Arată codul EAN');
  button.type = 'button';
  button.className = 'secondary';
  button.addEventListener('click', async () => {
    button.disabled = true;
    try {
      product.codes = await product.moreCodes();
      product.moreCodes = null;
      redraw();
    } catch (error) {
      console.warn(`The codes of ${product.id} were not read`, error);
      button.replaceWith(statusLine(STATUS.warning, error instanceof SupplierError ? error.message : 'Codurile nu au putut fi citite.'));
    }
  });
  return button;
}

function supplierItem(product, supplier, signedIn, redraw) {
  const picture = element('span');
  picture.className = 'picture';
  if (product.image) {
    const image = element('img');
    image.src = product.image;
    image.alt = '';
    image.loading = 'lazy';
    picture.append(image);
  }
  const item = element('li', picture, element('div', link(product.name, product.url),
    element('small', [product.brand, product.id].filter(Boolean).join(' · ')), priceLine(product, supplier, signedIn),
    ...product.codes.map(([title, codes]) => element('small', `${title}: ${codes.join(', ')}`)),
    element('small', `Găsit după: ${product.foundBy.join(', ')}`),
    ...product.moreCodes ? [moreCodesButton(product, redraw)] : []));
  item.className = 'product';
  return item;
}

/** What a supplier has for a code. An answer with prices is used again for a while instead of asking twice. */
async function searchOnce(supplier, code) {
  const key = `${supplier.name} ${code}`;
  const known = recent.get(key);
  if (known && Date.now() - known.time < RECENT_MS)
    return known.answer;
  const answer = await supplier.search(code);
  if (answer.signedIn)
    recent.set(key, { time: Date.now(), answer });
  return answer;
}

/**
 * Searches the codes at a supplier one after the other and shows the products as they come, each once, those found by the most
 * codes first. Of a code with more than one page of results, only the products with exactly this code. Stops at the first problem.
 */
async function showSupplier(supplier, box, codes, search) {
  const products = new Map(); // by number
  const notes = [];
  let signedIn = true;
  let hasLink = false;
  let progress = '';
  const draw = () => box.replaceChildren(
    element('h2', `${supplier.name} (${products.size})`), ...progress ? [statusLine(STATUS.info, progress)] : [], ...notes,
    element('ul', ...[...products.values()].sort((a, b) => b.foundBy.length - a.foundBy.length)
      .map(product => supplierItem(product, supplier, signedIn, draw))));

  for (const [i, code] of codes.entries()) {
    progress = `Se caută ${code} (${i + 1} din ${codes.length})...`;
    draw();
    let answer;
    try {
      answer = await searchOnce(supplier, code);
    } catch (error) {
      console.warn(`${supplier.name} search for ${code} failed`, error);
      if (search === searches) {
        progress = '';
        notes.push(statusLine(STATUS.warning, error instanceof SupplierError ? error.message
          : `Răspunsul de la ${supplier.name} nu a putut fi citit. Poate că site-ul s-a schimbat.`),
        statusLine(STATUS.info, link(`Caută ${code} pe site-ul ${supplier.name}`, supplier.searchPage(code))));
        draw();
      }
      return;
    }
    if (search !== searches)
      return; // the user has started another search
    const many = answer.total > supplier.page;
    for (const product of many ? answer.products.filter(product => hasCode(product, code)) : answer.products) {
      if (!products.has(product.id))
        products.set(product.id, { ...product, foundBy: [] });
      products.get(product.id).foundBy.push(code);
    }
    if (many) {
      hasLink = true;
      const count = Number.isFinite(answer.total) ? `${answer.total.toLocaleString('ro-RO')} rezultate, ` : '';
      notes.push(statusLine(STATUS.info, link(`${code}: ${count}vezi pe ${supplier.name}`, supplier.searchPage(code))));
    }
    if (!answer.signedIn && signedIn) {
      signedIn = false;
      notes.unshift(statusLine(STATUS.warning, link(`Conectează-te pe ${supplier.name} ca să vezi prețurile, apoi caută din nou.`, supplier.shop)));
    }
  }
  progress = '';
  if (!products.size && !hasLink)
    notes.push(statusLine(STATUS.info, `Niciun produs găsit pe ${supplier.name}.`));
  draw();
}

/** Searches the codes at every supplier at the same time. An earlier search that still runs is dropped. */
function showSuppliers(codes) {
  const search = ++searches;
  if (codes.length > MAX_CODES)
    return suppliers.replaceChildren(statusLine(STATUS.warning,
      `Sunt prea multe coduri (${codes.length}) pentru o căutare la furnizori. Scrie un cod mai exact.`));
  suppliers.replaceChildren(...SUPPLIERS.map(supplier => {
    const box = element('section');
    showSupplier(supplier, box, codes, search);
    return box;
  }));
}

/** Shows where the products are from and the outcome of the last search. */
function show() {
  const count = catalog?.products.length.toLocaleString('ro-RO');
  const date = catalog && new Date(catalog.syncedAt).toLocaleString('ro-RO', { dateStyle: 'short', timeStyle: 'short' });
  source.textContent = [problem, catalog && `Produse din SmartBill: ${count}, din ${date}.`].filter(Boolean).join(' ');
  if (!typed)
    return;
  if (!catalog && !problem)
    return results.replaceChildren(statusLine(STATUS.info, 'Se iau produsele din PAL Labels Printer...'));
  const { found, codes } = find(typed, catalog?.products ?? [], exclude.checked);
  const list = element('ul', ...codes.map(code => element('li', code)));
  list.id = 'codes';
  results.replaceChildren(
    ...found.length
      ? [statusLine(STATUS.ok, `„${typed}” este în SmartBill.`),
        element('h2', `Produse găsite (${found.length})`), element('ul', ...found.map(productItem))]
      : [catalog ? statusLine(STATUS.info, `„${typed}” nu este în SmartBill. Se caută doar codul scris.`)
        : statusLine(STATUS.warning, 'Nu există încă produse din SmartBill, deci se caută doar codul scris. Deschide PAL Labels Printer.')],
    element('h2', `Coduri căutate (${codes.length})`), list);
  if (codes.join('\n') !== searched) {
    searched = codes.join('\n');
    showSuppliers(codes);
  }
}

form.addEventListener('submit', event => {
  event.preventDefault();
  typed = input.value.trim();
  input.select(); // the next scan replaces it
  searched = '';
  if (!typed) {
    searches++;
    suppliers.replaceChildren();
    return results.replaceChildren(statusLine(STATUS.warning, 'Scrie sau scanează un cod.'));
  }
  show();
  refresh();
});

// Almost all barcodes in the catalog are the shop's own numbers, which no supplier knows, so they are left out at first.
exclude.checked = localStorage.getItem('excludeBarcode') !== 'false';
exclude.addEventListener('change', () => {
  localStorage.setItem('excludeBarcode', exclude.checked);
  show();
});

show();
refresh();
