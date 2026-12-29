'use strict';

// On SmartBill's inventory page, gives every product a button that adds its labels to the print list of PAL Labels Printer.
// The name, the code, the quantity (as the number of labels) and the price are those of the inventory, also when the product
// has others in SmartBill's catalog. The page shows the price only in the window of the row's pencil (Modificare produs), so a
// click on the button opens that window, reads it and closes it with its X. Nothing in SmartBill is changed.
// Runs after content.js and uses its helpers.

// The titles of the inventory table that are needed, as plain() gives them, and the one that is nowhere else on the page:
// the line above the table has fields with the same names as its columns.
const TITLES = { name: /^denumire( produs)?$/, code: /^cod produs$/, quantity: /^cantitate faptica$/ };
const ONLY_IN_TABLE = /^cantitate scriptica$/;
const PENCIL = '[class*="pencil"], .emitere_edit, .icon-edit, [title^="Modific"], [data-original-title^="Modific"]';

// The labels in the window of the pencil.
const WINDOW_NAME = /^denumire( produs)?$/;
const WINDOW_QUANTITY = /^cantitate faptica$/;
const WINDOW_PRICE = /^pret vanzare( cu tva)?$/;

const TABLE_LOOK_MS = 500;
const WINDOW_LOOK_MS = 100;
const STEADY_LOOKS = 3; // the window may open first and get the values of the product after
const WINDOW_TIMEOUT_MS = 8000;
const OK_MS = 5000;
const WARNING_MS = 12000;

/** The number in a text as SmartBill writes it ("1 310.50"), also with a decimal comma or a currency, or null. */
function numberIn(text) {
  const number = text.replace(/\s+/g, '').replace(/(lei|ron)$/i, '').replace(',', '.');
  return /^-?\d+(\.\d+)?$/.test(number) ? +number : null;
}

console.assert(numberIn(' 1 310.50 ') === 1310.5 && numberIn('310,00 lei') === 310 && numberIn('-2') === -2
  && [' ', '-', '1.234,50', '2 buc'].every(text => numberIn(text) === null), 'number');

const isShown = element => element.getClientRects().length > 0;

const oneLine = text => text.replace(/\s+/g, ' ').trim();

/** What a cell shows on one line, or the value of the field in it while it is being edited. */
function textIn(cell) {
  const field = [...cell?.querySelectorAll(FIELDS) ?? []].find(isShown);
  return oneLine(field ? field.value : cell?.innerText ?? '');
}

/** Where the needed columns of the inventory table are: the middle of each title's cell, from the left. Null without a table. */
function findColumns() {
  const texts = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  let titles = null;
  while (!titles && texts.nextNode()) {
    const { data, parentElement } = texts.currentNode;
    // The length spares the scripts in the page; the page can also hold a hidden copy of the titles.
    if (data.length < 100 && ONLY_IN_TABLE.test(plain(data)) && isShown(parentElement))
      titles = parentElement;
  }
  while (titles && !Object.values(TITLES).every(title => labelIn(titles, title)))
    titles = titles.parentElement;
  if (!titles)
    return null;
  return Object.fromEntries(Object.entries(TITLES).map(([name, title]) => {
    const label = labelIn(titles, title);
    const { left, right } = [...titles.children].find(cell => cell.contains(label)).getBoundingClientRect();
    return [name, (left + right) / 2];
  }));
}

/** The row of a pencil: the smallest element around it that reaches the names. SmartBill's rows are not always table rows. */
function rowAround(pencil, columns) {
  let row = pencil.parentElement;
  while (row && !(row.getBoundingClientRect().left < columns.name))
    row = row.parentElement;
  return row;
}

/** The name, the code and the quantity in a row, each from the cell that is under its title. */
function productIn(row, columns) {
  while (row.childElementCount === 1)
    row = row.firstElementChild;
  const under = middle => textIn([...row.children].find(cell => {
    const { left, right } = cell.getBoundingClientRect();
    return left <= middle && middle < right;
  }));
  return { name: under(columns.name), code: under(columns.code), quantity: numberIn(under(columns.quantity)) };
}

const fieldIn = (element, label) => [...element.querySelectorAll(FIELDS)].find(field => isShown(field) && rowOf(field, label));

/** The selling price in the open window of a product, or null while no window shows this product. */
function readWindow({ name, code, quantity }) {
  const price = fieldIn(document, WINDOW_PRICE);
  let box = price?.parentElement;
  while (box && !(fieldIn(box, WINDOW_NAME) && fieldIn(box, WINDOW_QUANTITY)))
    box = box.parentElement;
  if (!box)
    return null;
  // The window writes the code after the name.
  const title = oneLine(fieldIn(box, WINDOW_NAME).value);
  const isSame = (title.startsWith(name) || (code && title.includes(code)))
    && (quantity === null || numberIn(fieldIn(box, WINDOW_QUANTITY).value) === quantity);
  return isSame ? numberIn(price.value) : null;
}

/** Closes the window of the pencil with its X, which saves nothing. */
function closeWindow() {
  let box = fieldIn(document, WINDOW_PRICE)?.parentElement;
  let close;
  while (box && !(close = [...box.querySelectorAll('.close')].find(isShown)))
    box = box.parentElement;
  close?.click();
}

/** The selling price of a product, from the window of its pencil, or null when it cannot be read. */
async function readPrice(pencil, product) {
  pencil.click();
  let price = null;
  for (let looks = 0, end = Date.now() + WINDOW_TIMEOUT_MS; looks < STEADY_LOOKS && Date.now() < end;) {
    await new Promise(resolve => setTimeout(resolve, WINDOW_LOOK_MS));
    const seen = readWindow(product);
    looks = seen === null ? 0 : seen === price ? looks + 1 : 1;
    price = seen;
  }
  closeWindow();
  return price;
}

// In shadow roots, as in content.js, so SmartBill's styles and these do not affect each other.
const BUTTON_MARKUP = `
  <style>
    button { all: initial; box-sizing: border-box; width: 24px; height: 24px; vertical-align: middle; text-align: center;
             font: 16px/24px "Segoe Fluent Icons", "Segoe MDL2 Assets"; color: #202326; cursor: pointer; }
    button:hover { background: #DDE0E4; }
    button:active { background: #D0D4D9; }
    button:focus-visible { outline: 2px solid #202326; }
    button:disabled { color: #5C6370; cursor: default; }
  </style>
  <button type="button" title="Adaugă în lista de etichete" aria-label="Adaugă în lista de etichete">\uE749</button>`;

const RESULT_MARKUP = `
  <style>
    :host { all: initial; position: fixed; z-index: 2147483647; right: 16px; bottom: 16px; }
    div { display: flex; gap: 8px; box-sizing: border-box; max-width: min(440px, calc(100vw - 32px)); padding: 16px;
          border: 1px solid #8A9099; background: #FFFFFF; color: #202326; font: 13px/1.4 "Segoe UI", sans-serif; }
    div:empty { display: none; }
    i { font: normal 16px/18px "Segoe Fluent Icons", "Segoe MDL2 Assets"; }
  </style>
  <div role="status"></div>`;

let result = null; // the element with the outcome of the last click, in the corner of the page
let hiding = 0;

function showResult({ glyph, color }, text) {
  if (!result) {
    result = document.createElement('labels-result');
    result.attachShadow({ mode: 'open' }).innerHTML = RESULT_MARKUP;
  }
  // The page may have replaced its content since the last click.
  if (!result.isConnected)
    document.body.append(result);
  const box = result.shadowRoot.querySelector('div');
  const icon = document.createElement('i');
  icon.textContent = glyph;
  icon.style.color = color;
  icon.ariaHidden = 'true';
  box.replaceChildren(icon, text);
  clearTimeout(hiding);
  hiding = setTimeout(() => box.replaceChildren(), glyph === STATUS.ok.glyph ? OK_MS : WARNING_MS);
}

let busy = false; // one product at a time: there is one window

async function addToList(button, pencil) {
  if (busy)
    return;
  busy = button.disabled = true;
  try {
    const columns = findColumns();
    const product = productIn(rowAround(pencil, columns), columns);
    product.price = await readPrice(pencil, product);
    if (!(product.price > 0)) {
      console.warn('No selling price in the window of', product);
      return showResult(STATUS.warning, `Nu s-a adăugat: nu am găsit prețul de vânzare al produsului „${product.name}” în fereastra Modificare produs.`);
    }
    const { added, text } = await chrome.runtime.sendMessage(product);
    showResult(added ? STATUS.ok : STATUS.warning, text);
  } catch (error) {
    // The extension was reloaded or updated while this page stayed open.
    console.warn('The product was not sent', error);
    showResult(STATUS.warning, 'Reîncarcă pagina SmartBill (F5), apoi încearcă din nou.');
  } finally {
    busy = button.disabled = false;
  }
}

/** Puts the button after the pencil and the other icons of a row, or under them when it does not fit beside them. */
function addButton(pencil) {
  const host = document.createElement('labels-button');
  const root = host.attachShadow({ mode: 'open' });
  root.innerHTML = BUTTON_MARKUP;
  root.querySelector('button').addEventListener('click', event => addToList(event.currentTarget, pencil));
  // A click on a row of SmartBill can open the product.
  for (const type of ['mousedown', 'mouseup', 'click', 'dblclick'])
    host.addEventListener(type, event => event.stopPropagation());
  const cell = pencil.parentElement;
  cell.append(host);
  if (host.getBoundingClientRect().right > cell.getBoundingClientRect().right + 1)
    host.style.display = 'block';
}

/** Adds the button to every inventory row that does not have it: SmartBill draws the rows again after a change. */
function addButtons() {
  const pencils = [...document.querySelectorAll(PENCIL)].filter(isShown).map(icon => icon.closest('a, button') ?? icon)
    .filter(pencil => !pencil.parentElement.querySelector('labels-button'));
  const columns = pencils.length ? findColumns() : null;
  for (const pencil of columns ? pencils : []) {
    const row = rowAround(pencil, columns);
    // The first match in a row is its pencil; an icon after it can have a similar title.
    if (row && !row.querySelector('labels-button') && productIn(row, columns).name)
      addButton(pencil);
  }
}

setInterval(addButtons, TABLE_LOOK_MS);
