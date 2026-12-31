'use strict';

// Searches Granit for panel.js: reads the products from its search page and, for a signed-in customer, the prices from the
// request that the page sends after it opens. The names of the classes and attributes are those of the site and can change at any
// time. locale=ro, which also sets the language of the site in this browser, because the names of the codes are found by their
// Romanian titles.
const GRANIT_SHOP = 'https://www.granit-parts.ro';

const parseHtml = text => new DOMParser().parseFromString(text, 'text/html'); // runs no script and loads no picture

/** The codes among the attributes of a product, on the search page or on its own page. */
function granitCodes(element) {
  const listed = title => [...element.querySelectorAll('.datalist__entry')]
    .filter(entry => title.test(entry.querySelector('dt')?.textContent ?? ''))
    .flatMap(entry => entry.querySelector('dd').textContent.split(/[,;]/).map(code => code.trim()));
  return tidyCodes([['Cod original', listed(/original/i)], ['EAN', listed(/\bEAN\b/)]]);
}

function granitProduct(entry) {
  const id = entry.dataset.articleNumber;
  const url = `${GRANIT_SHOP}/e/product/${encodeURIComponent(id)}`;
  const image = entry.querySelector('.entdecken-productEntry__productimage')?.getAttribute('src');
  const order = entry.querySelector('[data-netprice]');
  return {
    id,
    name: entry.dataset.name || id, // starts with the brand
    brand: '',
    image: image ? new URL(image, GRANIT_SHOP).href : '',
    price: order ? { value: Number(order.dataset.netprice), currency: 'EUR' } : null, // "Toate prețurile sunt în € plus TVA"
    url,
    codes: granitCodes(entry),
    // The EAN is only on the page of the product.
    moreCodes: async () => granitCodes(parseHtml((await ask('Granit', `${url}?locale=ro`)).text)),
  };
}

/** Asks for the prices of the products and puts the answer into the search page the way the site's own script does. */
async function addGranitPrices(page, entries) {
  const joined = name => entries.map(entry => entry.dataset[name] ?? '').join('|');
  const { text } = await ask('Granit', `${GRANIT_SHOP}/e/product/pricesandavailabilities?` + new URLSearchParams({
    ids: joined('articleNumber'),
    quantities: entries.map(() => 1).join('|'),
    article_ids: joined('articleId'),
    alternative_article_checks: entries.map(() => '').join('|'),
    productPositionsInProductList: joined('productpositioninproductlist'),
    searchStepNames: entries[0].dataset.searchstepname ?? '',
    forceFullAtp: false,
  }), { headers: { 'X-Requested-With': 'XMLHttpRequest' } });
  for (const part of parseHtml(text).querySelectorAll('[data-selector]')) {
    const html = part.innerHTML.replace(/^\s*<!--([^]*)-->\s*$/, '$1');
    try {
      for (const target of page.querySelectorAll(part.dataset.selector))
        target.insertAdjacentHTML('beforeend', html);
    } catch (error) {
      console.info('Skipped a part of the prices', error); // jQuery takes selectors that the browser does not
    }
  }
  if (!page.querySelector('[data-netprice]'))
    console.warn('No price in the answer of Granit', text.slice(0, 2000));
}

const GRANIT = {
  name: 'Granit',
  page: 12,
  priceLabel: 'Preț net, fără TVA',
  shop: GRANIT_SHOP,
  searchPage: code => `${GRANIT_SHOP}/e/search?${new URLSearchParams({ q: code, locale: 'ro' })}`,
  async search(code) {
    const { url, text } = await ask('Granit', GRANIT.searchPage(code));
    // Granit opens another page for some words, such as its page about SKF.
    if (new URL(url).pathname !== '/e/search')
      return { products: [], total: Infinity, signedIn: true };
    const total = Number(text.match(/"countresult":(\d+)/)[1]);
    const page = parseHtml(text);
    const entries = [...page.querySelectorAll('.entdecken-productEntry')];
    if (total && !entries.length)
      throw new TypeError('No products on a search page with results');
    let signedIn = !page.querySelector('form[action="/sessions"] [type=password]');
    if (signedIn && entries.length) {
      try {
        await addGranitPrices(page, entries);
      } catch (error) {
        if (error.status !== 401)
          throw error;
        signedIn = false;
      }
    }
    return { products: entries.map(granitProduct), total, signedIn };
  },
};
