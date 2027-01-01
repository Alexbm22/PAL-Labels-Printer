'use strict';

// On SmartBill's inventory page, for the product chosen on the line that adds one: fills the purchase and the selling price from the
// file attached in the settings of the extension (settings.js) and shows over the line its row of the file, so that the user can
// check the values.
// Nothing is added to the inventory: the user does that with SmartBill's own button.
// Runs after content.js, labels.js and articles.js and uses their helpers. The ids are those of SmartBill's page and can change at
// any time.

const NO_PURCHASE_PRICE_DIVISOR = 1.25; // where S2S has no purchase price (Val. inventar is 0), it is Net articol / 1.25

/** The purchase price of an article without VAT, or 0 when the file has nothing to take it from. */
const purchasePriceOf = ({ inventoryValue, net }) =>
  inventoryValue > 0 ? inventoryValue : Number((net / NO_PURCHASE_PRICE_DIVISOR).toFixed(4));

/**
 * The article of a product, from its whole code in SmartBill. The codes before the barcode must be the same; when several articles
 * have them, the barcode decides. With the same barcode, the product may also have codes that were added in SmartBill. Anything
 * less, such as only the barcode or one of the codes, is often another product, so it gives nothing.
 */
function articleOf(code, articles) {
  const { supplier, barcode } = split(code.toLowerCase());
  const codes = codesIn(supplier);
  const sameCodes = articles.filter(article => codesIn(article.code.toLowerCase()).join(' ') === codes.join(' '));
  const sameBarcode = articles.filter(article => barcode && article.barcode.toLowerCase() === barcode);
  return [
    sameCodes.filter(article => sameBarcode.includes(article)),
    sameCodes,
    sameBarcode.filter(article => !supplier || codesIn(article.code.toLowerCase()).every(part => codes.includes(part))),
  ].find(found => found.length === 1)?.[0];
}

{
  const articles = [['A1', '111'], ['A1', '222'], ['B2 C3', '333'], ['D4', '444'], ['E5', '444']].map(([code, barcode]) => ({ code, barcode }));
  const check = (code, place) => console.assert(articleOf(code, articles) === articles[place], 'article of', code);
  check('a1 222', 1);
  check('A1 999', -1); // two articles
  check('B2, C3 999', 2);
  check('B2 X9 C3 333', 2);
  check('750 B2 999', -1);
  check('Z9 333', -1);
  check('D4 444', 3);
  console.assert(purchasePriceOf({ inventoryValue: 12.345, net: 23.4567 }) === 12.345 && purchasePriceOf({ inventoryValue: 0, net: 123.4567 }) === 98.7654
    && purchasePriceOf({ inventoryValue: null, net: null }) === 0, 'purchase price');
}

/**
 * A value of an article as its row shows it. Without a sign for thousands: near the prices of SmartBill, which have a decimal
 * point, "1.250" could be read as 1.25.
 */
const cellText = (field, value) => typeof value !== 'number' ? value ?? '' : value.toLocaleString('ro-RO',
  { style: field === 'vat' ? 'percent' : 'decimal', maximumFractionDigits: 4, useGrouping: false });

/** The row of an article in the file, under the titles of its columns. */
function fileRow(article) {
  const table = document.createElement('table');
  table.ariaLabel = 'Rândul din lista S2S';
  const titles = table.insertRow();
  const values = table.insertRow();
  for (const [field, title] of Object.entries(COLUMNS)) {
    const head = document.createElement('th');
    const cell = values.insertCell();
    titles.append(head);
    head.textContent = title;
    cell.textContent = cellText(field, article[field]);
    head.className = cell.className = NUMBER_FIELDS.includes(field) ? 'number' : '';
  }
  return table;
}

const NOTE_MARKUP = `
  <style>
    :host { all: initial; display: block; clear: both; }
    div { overflow-x: auto; font: 13px/18px "Segoe UI", sans-serif; color: #202326; }
    div > div { display: flex; gap: 4px; padding: 4px 0; }
    i { font: normal 14px/18px "Segoe Fluent Icons", "Segoe MDL2 Assets"; }
    table { width: 100%; border-collapse: collapse; }
    th, td { padding: 4px 8px; border-bottom: 1px solid #D3D7DC; background: #FFFFFF; text-align: left; vertical-align: top; }
    th { background: #E8EAED; font-size: 12px; font-weight: 600; }
    .number { text-align: right; }
    td.number { white-space: nowrap; }
  </style>
  <div role="status"></div>`;

/**
 * A place in the page: its element, show, which replaces what is in it, and say, which does that with [status, text] messages.
 * It takes room in the page only while there is something in it.
 */
function createNote() {
  const element = document.createElement('inventory-note');
  const root = element.attachShadow({ mode: 'open' });
  root.innerHTML = NOTE_MARKUP;
  const show = (...content) => {
    root.querySelector('div').replaceChildren(...content);
    element.style.position = content.length ? '' : 'absolute';
  };
  const say = (...messages) => show(...messages.map(([{ glyph, color }, text]) => {
    const line = document.createElement('div');
    const icon = document.createElement('i');
    icon.textContent = glyph;
    icon.style.color = color;
    icon.ariaHidden = 'true';
    line.append(icon, text);
    return line;
  }));
  return { element, show, say };
}

if (/\/inventar\//.test(location.pathname)) {
  const above = createNote(); // over the line: the row of the chosen product, or a warning while no file is attached
  const under = createNote(); // under the quantity, about the chosen product
  above.element.style.marginBottom = '8px';
  const filled = new Map(); // the prices written for the chosen product: field and value
  const corrected = new Set(); // the fields in which the user has typed since the article was found
  let isOn = false; // whether the file is used on this page, from the settings
  let seen = null; // the line at the last look: the code, and which prices SmartBill asks for
  let shown; // the article of the chosen product
  let typed = ''; // the code as the user is typing it
  let articles; // a promise of the articles in the file, read once because it takes a third of a second; undefined without a file
  // SmartBill hides the prices when it empties the line, and can fill it again, even with the same product, before the next look.
  const lineChanges = new MutationObserver(lookAtLine);

  /** Writes a value as if it was typed: SmartBill checks the line at every key. */
  function put(field, value) {
    field.value = value;
    field.dispatchEvent(new KeyboardEvent('keyup', { bubbles: true }));
  }

  /** SmartBill keeps the prices when another code is typed over the first, so those written for the product before are taken out. */
  function forget() {
    seen = null;
    for (const [field, value] of filled)
      if (field.value === value)
        put(field, '');
    filled.clear();
    under.show();
    if (articles)
      above.show();
  }

  /** Shows what the file has about the product with this code and fills the prices that SmartBill asks for. */
  async function complete(code, prices, look) {
    try {
      // After the extension is reloaded or updated, this page no longer hears of a new file.
      if (!chrome.runtime?.id)
        throw new Error('The extension was reloaded');
      const list = await articles;
      if (look !== seen || !list)
        return;
      const article = articleOf(code, list);
      if (article !== shown)
        corrected.clear();
      shown = article;
      if (!article)
        return under.say([STATUS.warning, 'Produsul nu este în lista din S2S. Verifică-l în S2S.']);
      above.show(fileRow(article));
      const values = [['preț de achiziție', purchasePriceOf(article)], ['preț de vânzare', article.gross]];
      const missing = [];
      prices.forEach((field, i) => {
        const [name, value] = values[i];
        // SmartBill does not ask for the prices of a product that it already has in stock.
        if (!isShown(field))
          return;
        if (!(value > 0))
          return missing.push(name);
        // The code can change and still be of the same article, as when a barcode is added to it.
        if (corrected.has(field) && field.value)
          return;
        put(field, String(value));
        filled.set(field, field.value);
      });
      const { barcode } = split(code);
      const messages = [];
      if (filled.has(prices[0]) && !(article.inventoryValue > 0))
        messages.push([STATUS.info, `Prețul de achiziție este calculat: Net articol / ${NO_PURCHASE_PRICE_DIVISOR.toLocaleString('ro-RO')}.`]);
      if (missing.length)
        messages.push([STATUS.warning, `Fără ${missing.join(' și ')} în lista din S2S: verifică produsul în S2S.`]);
      if (isLongBarcode(barcode) && barcode !== article.barcode)
        messages.push([STATUS.warning, `În S2S are alt cod de bare (${article.barcode}): verifică prețurile.`]);
      under.say(...messages);
    } catch (error) {
      console.warn('The article of the product was not read', error);
      under.say([STATUS.warning, 'Reîncarcă pagina SmartBill (F5), apoi alege din nou produsul.']);
    }
  }

  function lookAtLine() {
    const [code, quantity, ...prices] = ['product_code', 'quantity', 'purchase_price', 'sell_price'].map(id => document.getElementById(id));
    const barcodeRow = document.querySelector('barcode-field[line]'); // content.js puts it under the line
    if (!isOn || [code, quantity, ...prices, barcodeRow].includes(null))
      return;
    if (!under.element.isConnected) {
      const line = barcodeRow.previousElementSibling;
      line.before(above.element);
      barcodeRow.before(under.element);
      lineChanges.observe(line, { subtree: true, attributes: true, attributeFilter: ['style'] });
    }
    const shift = quantity.getBoundingClientRect().left - under.element.getBoundingClientRect().left;
    if (isShown(quantity) && shift)
      under.element.style.marginLeft = (parseFloat(under.element.style.marginLeft) || 0) + shift + 'px';

    const look = [code.value, ...prices.map(isShown)].join();
    if (look === seen)
      return;
    forget();
    // A code that is still being typed is not a product yet. The page writes the one of a chosen product by itself.
    if (code.value === typed && covered.get(code)?.owns(document.activeElement))
      return;
    seen = look;
    if (code.value)
      complete(code.value, prices, look);
    else
      shown = undefined;
  }

  /** Follows the settings: whether the file is used on this page, and which file it is. */
  async function useSettings() {
    const { articlesFile, fillInventory } = await chrome.storage.local.get({ articlesFile: null, fillInventory: true });
    forget(); // the chosen product is looked up again
    isOn = fillInventory;
    articles = isOn && articlesFile ? chrome.storage.local.get('articles').then(stored => stored.articles) : undefined;
    above.say(...isOn && !articlesFile ? [[STATUS.warning, 'Lista de articole din S2S nu este încărcată, deci prețurile nu se completează. '
      + 'Apasă pe iconița extensiei, apoi pe Setări și pe Deschide fișier.']] : []);
  }

  document.addEventListener('input', ({ target }) => {
    if (target.id === 'product_code')
      typed = target.value;
    else
      corrected.add(target);
  }, true);
  useSettings();
  chrome.storage.onChanged.addListener(({ articlesFile, fillInventory }) => (articlesFile || fillInventory) && useSettings());
  setInterval(lookAtLine, LOOK_MS);
}
