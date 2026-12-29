'use strict';

// Extension for cloud.smartbill.ro. SmartBill keeps one code per product; here it holds the supplier codes and, as its
// last part, the barcode ("RE504836 2938319389111"). In the windows that add or edit a product, and on the line that adds a
// product to a document (NIR, invoice), the extension shows that code as two fields, Cod produs and Cod de bare. SmartBill's
// own field stays underneath and always holds the whole code, so both parts are saved however the page saves them. Products
// are also scanned into the code field of a document, so there it gets every key pressed in Cod produs. Any other code field
// is left as it is and Cod de bare opens above it while it is in use.
// The extension saves nothing in SmartBill itself. It only reads SmartBill's product search, to find products with the same
// codes, and keeps the number of the last new barcode in the browser.

// The product search of SmartBill's own pages. It is not part of the documented API and can change at any time.
const SEARCH_URL = location.origin + '/nomenclator/produse/get_products/';
const TIMEOUT_MS = 5000;
const LOOK_MS = 200;
const MAX_TRIES = 5;
const BARCODE_PREFIX = '2900000';
const NUMBERS = 100000; // the 5 digits between the prefix and the check digit

// Glyphs of Segoe Fluent Icons / Segoe MDL2 Assets, as in the label app.
const GENERATE = { glyph: '\uE710', text: 'Generează' };
const CHECK = { glyph: '\uE721', text: 'Verifică' };
const STATUS = {
  info: { glyph: '\uE946', color: '#5C6370' },
  ok: { glyph: '\uE930', color: '#1E7B34' },
  warning: { glyph: '\uE7BA', color: '#8A5300' },
};

/** The check digit of a barcode (EAN-8, UPC-A, EAN-13, GTIN-14), from the digits before it. */
const checkDigit = digits =>
  (10 - [...digits].reverse().reduce((sum, digit, i) => sum + digit * (i % 2 ? 1 : 3), 0) % 10) % 10;

const isBarcode = text => /^(\d{8}|\d{12,14})$/.test(text) && checkDigit(text.slice(0, -1)) === +text.at(-1);

/** The codes in a product code, separated by spaces or commas as in the label app. */
const codesIn = text => text.split(/[\s,]+/).filter(Boolean);

/** True for a code that is surely a barcode. Many supplier codes have 8 digits, so those do not count. */
const isLongBarcode = code => code.length > 8 && isBarcode(code);

/**
 * A product code as supplier codes and barcode, which is the last code, valid or not, as in the label app. A code of one part
 * is a barcode only when it surely is one.
 */
function split(text) {
  const [, supplier, last] = text.trim().match(/^(.*?)([^\s,]*)$/s);
  return supplier || isLongBarcode(last) ? { supplier: supplier.trimEnd(), barcode: last } : { supplier: text.trim(), barcode: '' };
}

const join = (supplier, barcode) => [supplier.trim(), barcode].filter(Boolean).join(' ');

console.assert(checkDigit('280000001540') === 4 && isBarcode('5902618018819') && !isBarcode('5902618018818'), 'check digit');
console.assert(split('A 1, B-2 2800000015404').supplier === 'A 1, B-2' && split('525100 MER 41963').barcode === '41963'
  && split('TWTE152').barcode === '', 'split');
console.assert(['A, B , 2800000015404', '140019 140019 car', '2800000015404', 'TWTE152', ''].every(text =>
  join(split(text).supplier, split(text).barcode) === text), 'a code that is split and joined stays the same');

/** The new barcode with a number: 13 digits, in the form of the 2800000 barcodes on the old labels. */
function barcodeOf(number) {
  const digits = BARCODE_PREFIX + String(number).padStart(5, '0');
  return digits + checkDigit(digits);
}

console.assert(barcodeOf(1540) === '2900000015401' && isBarcode(barcodeOf(NUMBERS - 1)), 'new barcode');

const randomNumber = () => crypto.getRandomValues(new Uint32Array(1))[0] % NUMBERS;

// The number of the last new barcode on this computer, the same in every open page.
let lastNumber;
chrome.storage.local.get('lastNumber').then(stored => { lastNumber ??= stored.lastNumber; });
chrome.storage.onChanged.addListener(changes => { lastNumber = changes.lastNumber?.newValue ?? lastNumber; });

/**
 * The next new barcode. There are too few numbers to pick one at random each time, so every computer counts on from a random
 * number of its own: it does not repeat itself, and computers rarely meet. startAgain picks another random number.
 */
function nextBarcode(startAgain) {
  let number = lastNumber === undefined || startAgain ? randomNumber() : (lastNumber + 1) % NUMBERS;
  try {
    chrome.storage.local.set({ lastNumber: number });
    lastNumber = number;
  } catch (error) {
    // The extension was reloaded while this page stayed open: the other pages count on without this one.
    console.warn('The number of the new barcode was not kept', error);
    number = randomNumber();
  }
  return barcodeOf(number);
}

/** { products } whose code or name holds the text, or { problem } with the reason when there is no usable answer. */
async function search(text) {
  try {
    const response = await fetch(SEARCH_URL, {
      method: 'POST',
      headers: {
        'X-CSRFToken': document.cookie.match(/(?:^|; )csrftoken=([^;]*)/)?.[1] ?? '',
        'X-Requested-With': 'XMLHttpRequest',
      },
      body: new URLSearchParams({ search_term: text, use_product_code: 'true' }),
      signal: AbortSignal.timeout(TIMEOUT_MS),
    });
    if (!response.ok)
      return { problem: 'eroare HTTP ' + response.status };
    const { result } = await response.json();
    const products = result.filter(product => typeof product.code === 'string');
    if (result.length && !products.length)
      throw new TypeError('The products in the answer have no code');
    return { products };
  } catch (error) {
    console.warn('SmartBill product search failed', error);
    return { problem: error.name === 'TimeoutError' ? `niciun răspuns în ${TIMEOUT_MS / 1000} secunde` : 'răspuns neașteptat' };
  }
}

const WINDOW = '.modal, [role=dialog]';
const FIELDS = 'input:not([type=hidden]), select, textarea';
const WINDOW_LABEL = /^cod produs$/;
const LABEL = /^cod( produs)?$/;
const QUANTITY_LABEL = /^cant(itate)?\b/;

const isTextInput = element => element instanceof HTMLInputElement && ['text', 'search'].includes(element.type)
  && !element.readOnly && !element.disabled;

/** Lower case words, without diacritics, colons and the star of a required field. */
const plain = text => text.normalize('NFD').replace(/[\p{M}*:]/gu, '').replace(/\s+/g, ' ').trim().toLowerCase();

/** The text node inside an element that is the whole label, or null. */
function labelIn(element, label) {
  const texts = document.createTreeWalker(element, NodeFilter.SHOW_TEXT);
  while (texts.nextNode())
    if (label.test(plain(texts.currentNode.data)))
      return texts.currentNode;
  return null;
}

/** The smallest element that holds a field and its label but no other field, or null; always null for a checkbox. */
function rowOf(field, label) {
  // A long table can have a checkbox in every row, and looking around each of them would freeze the page for seconds.
  if (field.type === 'checkbox')
    return null;
  for (let row = field.parentElement; row?.querySelectorAll(FIELDS).length === 1; row = row.parentElement)
    if (labelIn(row, label))
      return row;
  return null;
}

/** True for the code field of a window that adds or edits a product: its label is Cod produs, or its id or name says so. */
const isWindowField = field => isTextInput(field) && Boolean(field.closest(WINDOW)) && Boolean(rowOf(field, WINDOW_LABEL)
  || [...field.labels].some(element => labelIn(element, WINDOW_LABEL))
  || [field.id, field.name].some(name => /(^|[_-])(product[_-]?code|cod[_-]?produs)$/i.test(name)));

/** The line that adds a product to a document: the smallest element with this code field and one for a quantity, or null. */
function lineOf(field) {
  const row = isTextInput(field) ? rowOf(field, LABEL) : null;
  if (!row)
    return null;
  const others = [...document.querySelectorAll(FIELDS)].filter(other => other !== field);
  const quantities = others.filter(other => rowOf(other, QUANTITY_LABEL));
  let line = row.parentElement;
  while (line && !quantities.some(quantity => line.contains(quantity)))
    line = line.parentElement;
  // With a second code field it is not a line but a part of the page, such as a filter and the line under it.
  if (!line || line === document.body || others.some(other => line.contains(other) && (covered.has(other) || rowOf(other, LABEL))))
    return null;
  // Only rows can follow a table row.
  return line.matches('tr, tbody') ? line.closest('table') : line;
}

/** True for a text field whose id, name, placeholder or label names a product code, not another kind of code. */
function isCodeField(field) {
  if (!isTextInput(field))
    return false;
  const words = plain([field.id, field.name, field.placeholder, field.title, field.ariaLabel, ...Array.from(field.labels, label => label.textContent)]
    .join(' ').replace(/([a-z])([A-Z])/g, '$1 $2').replace(/[_-]/g, ' '));
  return Boolean(rowOf(field, LABEL)) || (/\b(cod|codul|code)\b/.test(words)
    && !/\b(fiscal|postal|zip|iban|swift|client\w*|furnizor\w*|supplier|country|tara|tarii|judet\w*|dial|vat|tva|nc|cn|cpv|cif|otp|2fa|twofa|sms|email|user|utilizator|promo\w*|voucher|discount)\b/.test(words));
}

// The button and the message are in a shadow root, so SmartBill's styles and these do not affect each other. The input is
// an ordinary one of the page, with SmartBill's own look in a window.
const MARKUP = `
  <style>
    :host { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 8px; }
    :host([floating]) { all: initial; position: fixed; z-index: 2147483647; display: flex; flex-wrap: wrap; align-items: center;
                        gap: 4px 8px; box-sizing: border-box; width: 360px; max-width: calc(100vw - 8px); padding: 8px;
                        border: 1px solid #8A9099; background: #FFFFFF; }
    :host([line]) { clear: both; box-sizing: border-box; width: 360px; max-width: 100%; padding-top: 8px; margin-left: var(--left); }
    :host([line]) b { flex-basis: 100%; }
    ::slotted(input) { flex: 1 1 128px !important; width: auto !important; min-width: 0 !important; }
    :host([line]) ::slotted(input) { flex: 0 1 max(128px, var(--width)) !important; }
    :host([floating]) ::slotted(input) { box-sizing: border-box !important; height: 32px !important; margin: 0 !important;
                        padding: 4px 8px !important; border: 1px solid #8A9099 !important; background: #FFFFFF !important;
                        color: #202326 !important; font: 13px/1.4 "Segoe UI", sans-serif !important; }
    b, button, .message { all: initial; font: 13px/1.4 "Segoe UI", sans-serif; color: #202326; }
    button { display: flex; align-items: center; gap: 8px; box-sizing: border-box; min-height: 30px; padding: 4px 8px;
             border: 1px solid #8A9099; background: #E8EAED; cursor: pointer; }
    button:hover { background: #DDE0E4; }
    button:active { background: #D0D4D9; }
    button:disabled { background: #E4E6E9; color: #5C6370; cursor: default; }
    .message { display: flex; gap: 4px; flex-basis: 100%; min-height: 17px; font-size: 12px; }
    i { font: normal 16px "Segoe Fluent Icons", "Segoe MDL2 Assets"; }
    .message i { font-size: 14px; line-height: 17px; }
    .message span { overflow: hidden; text-overflow: ellipsis; }
    [hidden] { display: none !important; }
  </style>
  <b>Cod de bare</b>
  <slot></slot>
  <button type="button" tabindex="-1" title="Alt+B"><i></i><span></span></button>
  <div class="message" role="status"><i></i><span></span></div>`;

// SmartBill's field under Cod produs: not seen, but still there for the page, which may skip fields that are not displayed.
const COVERED = ';position:absolute!important;width:1px!important;min-width:0!important;height:1px!important;'
  + 'padding:0!important;border:0!important;opacity:0!important;pointer-events:none!important';

function createInput(label) {
  const input = document.createElement('input');
  input.type = 'text';
  input.autocomplete = 'off';
  input.ariaLabel = label;
  return input;
}

function write(element, { glyph, text }) {
  if (element.textContent === glyph + text)
    return;
  element.querySelector('i').textContent = glyph;
  element.querySelector('span').textContent = text;
}

/** A copy of the row of a field, or null when the row holds more than the label and the field. */
function copyRow(row) {
  const isPlain = row?.parentElement.closest(WINDOW) && LABEL.test(plain(row.textContent)) && !row.querySelector('button, a');
  return isPlain ? row.cloneNode(true) : null;
}

/**
 * Adds Cod de bare, with its button and message, to a code field of SmartBill. In a window and on the line of a document a
 * Cod produs field covers SmartBill's. Cod de bare gets a row of its own in a window, a copy of SmartBill's, or else a place
 * under the field; on a document it is under the line. Without a window or a line it opens above SmartBill's field.
 */
function addControls(field, inWindow, line = null) {
  const covers = inWindow || Boolean(line);
  const host = document.createElement('barcode-field');
  const root = host.attachShadow({ mode: 'open' });
  root.innerHTML = MARKUP;
  const button = root.querySelector('button');
  const message = root.querySelector('.message');
  const barcode = createInput('Cod de bare');
  host.append(barcode);
  // In a field that is not covered the supplier codes are typed in SmartBill's; here they are only remembered.
  const supplier = covers ? createInput('Cod produs') : { value: '' };
  const limit = +(field.dataset.maxlength || field.dataset.maxLength) || (field.maxLength > 0 ? field.maxLength : Infinity);

  let copy = null; // the row of Cod de bare
  let known = null; // the code in SmartBill's field at the last look
  let loaded = ''; // the code the page put there itself: in a window, that of the product being edited
  let told = ''; // the code SmartBill has last been told about, as when its own field is left
  let checks = 0; // a check is outdated when a newer one, or a change, has raised this number
  let busy = false;

  const tell = type => field.dispatchEvent(new Event(type, { bubbles: true }));

  /** Shows a message, or without one a hint, except above a field. */
  function say(status, text) {
    message.hidden = !status && !covers;
    message.style.color = (status ?? STATUS.info).color;
    // Only a warning makes a window taller: its save button must not move while it is being clicked.
    message.style.whiteSpace = covers && status !== STATUS.warning ? 'nowrap' : 'normal';
    write(message, { glyph: status?.glyph ?? '', text: text ?? (barcode.value ? '' : 'Scanează-l sau generează unul.') });
    refreshButton();
  }

  function refreshButton() {
    write(button, barcode.value ? CHECK : GENERATE);
    button.disabled = busy || field.disabled || field.readOnly;
  }

  /** Shows what the page, or in a field that is not covered the user, has put in SmartBill's field since the last look. */
  function look() {
    if (field.value !== known) {
      loaded = known = told = field.value;
      const parts = split(known);
      // In a field that is not covered the user may still be typing supplier codes, so there only a sure barcode counts.
      ({ supplier: supplier.value, barcode: barcode.value } = covers || isLongBarcode(parts.barcode) ? parts
        : { supplier: known.trim(), barcode: '' });
      outdate();
    }
    refreshButton();
    if (!covers)
      return;
    const display = field.getClientRects().length ? '' : 'none';
    supplier.style.display = (copy ?? host).style.display = display;
    supplier.disabled = barcode.disabled = field.disabled;
    supplier.readOnly = barcode.readOnly = field.readOnly;
    // SmartBill marks a wrong field with a class.
    if (supplier.className !== field.className)
      supplier.className = field.className;
    if (line && !display)
      alignWithSupplier();
  }

  /** Puts Cod de bare, which is under the line, right under Cod produs and makes it as wide. */
  function alignWithSupplier() {
    const box = supplier.getBoundingClientRect();
    const page = host.parentElement;
    const start = page.getBoundingClientRect().left + page.clientLeft + parseFloat(getComputedStyle(page).paddingLeft);
    const room = parseFloat(getComputedStyle(page).width) - host.offsetWidth;
    for (const [name, value] of [['--left', Math.max(0, Math.min(box.left - start, room))], ['--width', box.width]])
      if (host.style.getPropertyValue(name) !== value + 'px')
        host.style.setProperty(name, value + 'px');
  }

  /** Forgets the last message and any check in progress, which no longer match the fields. */
  function outdate() {
    checks++;
    busy = false;
    say();
  }

  /** After every change in the two fields: SmartBill's field gets the whole code. */
  function edited() {
    outdate();
    known = field.value = join(supplier.value, barcode.value);
    if (covers)
      tell('input');
  }

  /** When a changed field is left: SmartBill is told, as when its own field is left, and the codes are looked up. */
  async function entered(isNew = false) {
    // The page may have just emptied its field, as after a scan.
    if (covers)
      look();
    const hadBarcode = Boolean(barcode.value);
    // The code of a product that exists must stay the same on a document, so there only a barcode at its end is moved.
    if ((inWindow || (line && isLongBarcode(split(supplier.value).barcode))) && takeBarcode())
      edited();
    if (known === told)
      return false;
    told = known;
    if (!covers)
      tell('input');
    tell('change');
    // A code scanned or typed whole on a document is usually of a product that exists, so it is not looked up.
    return line && !hadBarcode ? false : check(isNew);
  }

  /** Moves a barcode typed among the supplier codes to its own field. False when there is none to move. */
  function takeBarcode() {
    const codes = codesIn(supplier.value);
    const found = codes.findLast(isLongBarcode);
    if (barcode.value || !found || codes.length === 1)
      return false;
    const parts = split(supplier.value);
    barcode.value = found;
    supplier.value = parts.barcode === found ? parts.supplier : supplier.value.replace(new RegExp(`(^|[\\s,]+)${found}(?![^\\s,])`), '').trim();
    return true;
  }

  /** The button: looks up the barcode in the field, or puts a new one in the empty field. */
  async function run() {
    look();
    if (barcode.value)
      return check();
    if (takeBarcode()) {
      edited();
      return entered();
    }
    for (let tries = 0; tries < MAX_TRIES; tries++) {
      const code = nextBarcode(tries > 0);
      if (join(supplier.value, code).length > limit)
        return say(STATUS.warning, `Codul de bare nu încape: SmartBill acceptă cel mult ${limit} de caractere cu tot cu codul de produs.`);
      barcode.value = code;
      edited();
      if (!await entered(true))
        return;
    }
    check();
  }

  /**
   * Looks for other products with the same barcode or with one of the supplier codes, and says what it has found. For a new
   * barcode that another product has, it only returns true, so that the next one can be tried.
   */
  async function check(isNew = false) {
    outdate();
    const current = checks;
    const bar = barcode.value;
    // Short parts and words ("JD", "FERMIT") are on many products.
    const codes = [...new Set([...codesIn(supplier.value).filter(code => code.length > 3 && /\d/.test(code)), bar])].filter(Boolean);
    const own = inWindow ? loaded : known;
    if (bar) {
      busy = true;
      say(STATUS.info, 'Se caută în SmartBill…');
    }
    const answers = await Promise.all(codes.map(search));
    if (current !== checks)
      return false;
    busy = false;
    const others = codes.map((code, i) => (answers[i].products ?? []).filter(product => product.code !== own
      && codesIn(product.code).some(other => other.toLowerCase() === code.toLowerCase())));
    if (isNew && others[codes.indexOf(bar)].length)
      return true;

    const notes = [];
    if (/^\d+$/.test(bar) && !isBarcode(bar))
      notes.push('Codul de bare pare greșit. Verifică cifrele sau scanează-l din nou.');
    if (known.length > limit)
      notes.push(`Codul are ${known.length} de caractere, iar SmartBill acceptă cel mult ${limit}.`);
    others.forEach((products, i) => {
      const names = products.slice(0, 3).map(product => `${product.name} (${product.code})`).join('; ');
      if (products.length)
        notes.push(`${codes[i]} există deja: ${names}${products.length > 3 ? ` și încă ${products.length - 3}` : ''}.`);
    });
    const problem = answers.find(answer => answer.problem)?.problem;
    if (problem)
      notes.push(`Nu am putut căuta în SmartBill: ${problem}.`);
    if (notes.length)
      say(STATUS.warning, notes.join(' '));
    else if (bar)
      say(STATUS.ok, 'Niciun alt produs găsit cu acest cod.');
    return false;
  }

  /** Gives SmartBill's field a key pressed in Cod produs, as a scanner's Enter, and lets the page refuse it. */
  function passOn(event) {
    event.stopPropagation();
    if (!event.defaultPrevented && !field.dispatchEvent(new KeyboardEvent(event.type, event)))
      event.preventDefault();
    look();
  }

  /** Keeps the controls above a field that is not covered while the page scrolls or changes. */
  function follow() {
    const box = field.getBoundingClientRect();
    if (!box.width)
      host.remove();
    if (!host.isConnected)
      return;
    look();
    const above = box.top - host.offsetHeight - 4;
    host.style.left = Math.max(4, Math.min(box.left, innerWidth - host.offsetWidth - 8)) + 'px';
    host.style.top = (above >= 0 ? above : box.bottom + 4) + 'px';
    requestAnimationFrame(follow);
  }

  barcode.addEventListener('input', () => {
    // A space or a comma would make two codes of it.
    if (/[\s,]/.test(barcode.value))
      barcode.value = barcode.value.replace(/[\s,]+/g, '');
    edited();
  });
  barcode.addEventListener('change', () => entered());
  // The window may have just been given another product.
  barcode.addEventListener('focus', look);
  barcode.addEventListener('keydown', event => {
    if (event.key !== 'Enter')
      return;
    // A scanner ends with Enter, which must not save the product. Leaving the field looks the code up.
    event.preventDefault();
    barcode.blur();
    (covers ? barcode : field).focus();
  });
  button.addEventListener('click', () => run());
  // The focus stays where it is on a click on the button or the message.
  host.addEventListener('mousedown', event => {
    if (event.composedPath()[0] !== barcode)
      event.preventDefault();
  });

  if (covers) {
    supplier.className = field.className;
    supplier.placeholder = field.placeholder;
    supplier.style.cssText = barcode.style.cssText = field.style.cssText;
    if (field.maxLength > 0)
      supplier.maxLength = field.maxLength;
    // "required" is also a rule of the page's form validation.
    barcode.className = field.className.replace(/\brequired\b/, '');
    supplier.addEventListener('input', edited);
    supplier.addEventListener('change', () => entered());
    supplier.addEventListener('focus', look);

    const row = rowOf(field, LABEL);
    copy = line ? null : copyRow(row);
    if (copy) {
      for (const element of [copy, ...copy.querySelectorAll('[id], [for]')])
        ['id', 'for'].forEach(name => element.removeAttribute(name));
      const text = labelIn(copy, LABEL);
      const label = text.parentElement;
      text.data = 'Cod de bare';
      // SmartBill does not ask for a barcode, so the star of a required field goes.
      if (!label.querySelector(FIELDS))
        label.replaceChildren(text);
      label.addEventListener('click', () => barcode.focus());
      copy.querySelector(FIELDS).replaceWith(host);
      root.querySelector('b').hidden = true;
      row.after(copy);
    } else if (line) {
      const text = labelIn(row, LABEL);
      const { font, color } = getComputedStyle(text.parentElement);
      Object.assign(root.querySelector('b').style, { font, color });
      text.data = 'Cod produs';
      host.setAttribute('line', '');
      line.after(host);
      // The page only hears of these through its own field, which holds the whole code.
      for (const type of ['input', 'change', 'keydown', 'keypress', 'keyup'])
        for (const input of [supplier, barcode])
          input.addEventListener(type, input === supplier && type.startsWith('key') ? passOn : event => event.stopPropagation());
      // The page selects a code so that the next scan replaces it.
      field.addEventListener('select', () => supplier.select());
    } else {
      field.after(host);
    }
    field.after(supplier);
    field.style.cssText += COVERED;
    field.tabIndex = -1;
    field.addEventListener('focus', () => supplier.focus());
    look();
  } else {
    host.setAttribute('floating', '');
    // The page does not see these clicks, so none of its menus or windows closes.
    for (const type of ['mousedown', 'mouseup', 'click'])
      host.addEventListener(type, event => event.stopPropagation());
    // A window takes the focus back from anything outside it.
    (field.closest(WINDOW) ?? document.documentElement).append(host);
    follow();
  }

  return {
    look, run, say,
    focus: () => supplier.focus(),
    isOpen: () => host.isConnected,
    isBusy: () => busy,
    owns: element => [field, supplier, barcode].includes(element),
    remove: () => [supplier, copy, host].forEach(element => element?.remove?.()),
  };
}

const covered = new Map(); // the code field of each product window and document line, with its controls
const noLine = new WeakSet(); // fields that are not on a document line: looking for one several times a second is slow
let floating = null; // the controls above any other code field

/** Adds the two fields if this is the code field of a product window or a document line. True when it has them. */
function cover(field) {
  if (!covered.has(field) && isTextInput(field) && field.getClientRects().length) {
    const inWindow = isWindowField(field);
    const line = inWindow || noLine.has(field) ? null : lineOf(field);
    if (!inWindow && !line) {
      noLine.add(field);
      return false;
    }
    const controls = addControls(field, inWindow, line);
    covered.set(field, controls);
    // Only now is Cod produs known as one of the two fields, so nothing opens above it.
    if (document.activeElement === field)
      controls.focus();
  }
  return covered.has(field);
}

/** Adds the two fields to every product window and document line shown since the last look, and refreshes the others. */
function lookAtPage() {
  document.querySelectorAll('input').forEach(cover);
  for (const [field, controls] of covered) {
    if (field.isConnected) {
      controls.look();
    } else {
      controls.remove();
      covered.delete(field);
    }
  }
}

function openAbove(field) {
  floating?.remove();
  floating = field && addControls(field, false);
}

/** Opens Cod de bare above a code field that is not covered, and closes it when the focus goes elsewhere. */
function focused(element) {
  if ([...covered.values()].some(controls => controls.owns(element)))
    return openAbove(null);
  const isCode = isCodeField(element);
  // The result of a check in progress stays in view until the next change of focus.
  if (floating?.isOpen() && (floating.owns(element) || (floating.isBusy() && !isCode)))
    return;
  // The page may have completed the line since the field was looked at.
  noLine.delete(element);
  if (!isCode || !cover(element))
    openAbove(isCode ? element : null);
}

document.addEventListener('focusin', event => focused(event.composedPath()[0]));

document.addEventListener('keydown', event => {
  const target = event.composedPath()[0];
  if (event.code !== 'KeyB' || !event.altKey || event.ctrlKey || event.shiftKey || event.metaKey || !isTextInput(target))
    return;
  event.preventDefault();
  // In a product window it works from every field, on a document from the two fields.
  const box = target.closest(WINDOW);
  const controls = floating?.isOpen() && floating.owns(target) ? floating : [...covered].find(([field, controls]) => controls.owns(target) || box?.contains(field))?.[1];
  if (controls)
    return controls.run();
  // Names a field that was not recognized, so it can be added to isCodeField. Nothing is written until the button is used.
  openAbove(target);
  floating.say(STATUS.info, `Câmp nerecunoscut: id „${target.id}”, name „${target.name}”.`);
}, true);

setInterval(lookAtPage, LOOK_MS);
focused(document.activeElement); // a field the page has focused before this script ran
