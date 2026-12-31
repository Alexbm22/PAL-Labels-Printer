'use strict';

// Sends a product to PAL Labels Printer on the same computer, for labels.js. The browser lets only the background of an
// extension reach a program on the computer, not SmartBill's page or a script in it.
const APP_URL = 'http://localhost:47391/'; // the same as in Printing/ExportListener.cs, panel.js and manifest.json
const TIMEOUT_MS = 5000;

/** { added, text }: whether the product is in the print list and what to tell the user. */
async function send(product) {
  try {
    const response = await fetch(APP_URL, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(product),
      signal: AbortSignal.timeout(TIMEOUT_MS),
    });
    return { added: response.ok, text: await response.text() || `PAL Labels Printer nu a acceptat produsul (eroare HTTP ${response.status}).` };
  } catch (error) {
    console.warn('The product was not sent to PAL Labels Printer', error);
    return { added: false, text: error.name === 'TimeoutError'
      ? 'PAL Labels Printer nu a răspuns. Verifică lista de printare înainte să încerci din nou.'
      : 'Deschide PAL Labels Printer pe acest calculator, apoi încearcă din nou.' };
  }
}

chrome.runtime.onMessage.addListener((product, sender, reply) => {
  send(product).then(reply);
  return true; // the reply comes later
});

// A click on the extension's icon opens panel.html.
chrome.sidePanel.setPanelBehavior({ openPanelOnActionClick: true });
