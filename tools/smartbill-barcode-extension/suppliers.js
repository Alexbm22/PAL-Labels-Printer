'use strict';

// What kramp.js and granit.js share. A supplier is
//   { name, page, priceLabel, shop, searchPage(code), search(code) }
// where `page` is the most results it gives at once, and search returns { products, total, signedIn } or throws. A product is
//   { id, name, brand, image, price: { value, currency } or null, url, codes: [[title, codes], ...], moreCodes }
// where moreCodes, when there is one, asks the supplier for all the codes of the product, in the form of `codes`.
const SUPPLIER_TIMEOUT_MS = 15000;
const ALTERNATIVES = 'Alternative'; // the codes of other products that fit

/** Why a supplier gave no results, in a message for the user. */
class SupplierError extends Error {}

/** { url, text } of a supplier's answer, asked with the sign-in this browser has there. SupplierError when it refuses. */
async function ask(name, url, options = {}) {
  let response, text;
  try {
    response = await fetch(url, { credentials: 'include', signal: AbortSignal.timeout(SUPPLIER_TIMEOUT_MS), ...options });
    text = await response.text();
  } catch (error) {
    throw new SupplierError(error.name === 'TimeoutError' ? `${name} nu a răspuns la timp.` : `${name} nu poate fi accesat. Verifică internetul.`, { cause: error });
  }
  if (!response.ok)
    throw Object.assign(new SupplierError(`${name} a refuzat căutarea (eroare HTTP ${response.status}).`), { status: response.status });
  return { url: response.url, text };
}

/** The kinds of codes that are not empty, with each code once. */
const tidyCodes = codes => codes.map(([title, list]) => [title, [...new Set((list ?? []).filter(Boolean))]]).filter(([, list]) => list.length);

/** The letters and digits of a code: suppliers write the same code with other separators. */
const plainCode = code => code.toLowerCase().replace(/[^\p{L}\d]/gu, '');

/** True when the code is one of the product's own, not that of an alternative. */
const hasCode = (product, code) => [product.id, ...product.codes.flatMap(([title, list]) => title === ALTERNATIVES ? [] : list)]
  .some(other => plainCode(other) === plainCode(code));
