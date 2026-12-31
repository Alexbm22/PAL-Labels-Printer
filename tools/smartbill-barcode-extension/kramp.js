'use strict';

// Searches Kramp for panel.js, with the request that Kramp's own search page sends. It is not a documented API and can change at
// any time.
const KRAMP_SHOP = 'https://www.kramp.com/shop-ro/ro';
const KRAMP_PAGE = 30;

const KRAMP_QUERY = `query Search($term: String!) {
  search_items(search_term: $term, page: 1, page_size: ${KRAMP_PAGE}, catalog_id: "STEPWeb",
      filters: { value_filters: [], values_filters: [], range_filters: [] }) {
    statistics { total_results }
    items {
      id name { value } brand { id name } eans replaces replaced_by_item { id }
      assets(usage_type: ["asrPrimaryImage"]) { url }
      displayableAttributes { attribute { id } values { value } }
      merchandising_associations { type item { item { id } } }
      price_information { unit_net_price { currency value } }
    }
  }
}`;

function krampProduct(item) {
  const others = (item.merchandising_associations ?? []).filter(link => link.type === 'ALTERNATIVE').map(link => link.item?.item?.id);
  const original = (item.displayableAttributes ?? []).filter(({ attribute }) => /^taOriginalNumber/.test(attribute.id))
    .flatMap(({ values }) => values.map(({ value }) => value));
  return {
    id: item.id,
    name: item.name?.value || item.id,
    brand: item.brand?.name === 'Unbranded' ? '' : item.brand?.name ?? '',
    image: item.assets?.[0] ? item.assets[0].url + '?profile=kramps' : '',
    price: item.price_information?.unit_net_price ?? null,
    // The page of a product is found by its number; Kramp corrects the words before it.
    url: `${KRAMP_SHOP}/p/produs--${encodeURIComponent(item.id)}`,
    codes: tidyCodes([['EAN', item.eans], ['Număr original', original], ['Înlocuiește', item.replaces],
      ['Înlocuit de', [item.replaced_by_item?.id]], [ALTERNATIVES, others]]),
  };
}

const KRAMP = {
  name: 'Kramp',
  page: KRAMP_PAGE,
  priceLabel: 'Preț net',
  shop: KRAMP_SHOP,
  searchPage: code => `${KRAMP_SHOP}/search/${encodeURIComponent(code)}`,
  async search(code) {
    const { text } = await ask('Kramp', 'https://www.kramp.com/graphql/webshop', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'ctx-locale': 'ro_RO', 'ctx-corporate-identity': 'kramp' },
      body: JSON.stringify({ query: KRAMP_QUERY, variables: { term: code } }),
    });
    const { data, errors = [] } = JSON.parse(text);
    // Without a sign-in, Kramp answers with everything but the prices, and an error for each of those.
    const signedIn = !errors.some(error => /unauthenticated/i.test(`${error.message} ${error.extensions?.code}`));
    if (!data?.search_items && !signedIn)
      throw new SupplierError('Conectarea la Kramp a expirat. Conectează-te din nou pe site-ul Kramp.');
    const { items, statistics } = data.search_items;
    return { products: items.map(krampProduct), total: statistics.total_results, signedIn };
  },
};
