'use strict';

// The settings, shown in the side panel instead of the search (panel.js). They hold one file with the shop's articles, for
// inventories. It is read here by articles.js and sent nowhere. The articles are kept in chrome.storage.local, which the scripts
// in SmartBill's pages can read too: `articles`, `articlesFile` with { name, attachedAt, count }, and `fillInventory`, which is
// false when they are not used on the inventory page (inventory.js).
const fileInput = document.getElementById('file');
const fileButton = document.getElementById('open-file');
const fileStatus = document.getElementById('file-status');
const fillBox = document.getElementById('fill-inventory');

/** Shows the settings as they are kept and, after a file that was refused, the reason. */
async function showState(refusal) {
  const { articlesFile, fillInventory } = await chrome.storage.local.get({ articlesFile: null, fillInventory: true });
  fillBox.checked = fillInventory;
  const date = articlesFile && new Date(articlesFile.attachedAt).toLocaleString('ro-RO', { dateStyle: 'short', timeStyle: 'short' });
  fileStatus.replaceChildren(
    ...refusal ? [statusLine(STATUS.error, refusal)] : [],
    articlesFile
      ? statusLine(STATUS.ok, `Fișier încărcat: „${articlesFile.name}”, la ${date}. Articole: ${articlesFile.count.toLocaleString('ro-RO')}.`)
      : statusLine(STATUS.info, 'Nu ai încărcat niciun fișier.'));
}

/** Replaces the attached file. One that is refused changes nothing. */
async function attach(file) {
  fileButton.disabled = true;
  fileStatus.replaceChildren(statusLine(STATUS.info, `Se citește „${file.name}”...`));
  let refusal = '';
  try {
    const articles = await readArticles(file);
    await chrome.storage.local.set({
      articles,
      articlesFile: { name: file.name, attachedAt: new Date().toISOString(), count: articles.length },
    });
  } catch (error) {
    if (!(error instanceof FileError))
      console.warn(`The file ${file.name} was not attached`, error);
    refusal = `„${file.name}” nu a fost încărcat. ` + (error instanceof FileError ? error.message
      : 'Nu a putut fi citit. Deschide-l în Excel, salvează-l din nou ca .xlsx și încearcă încă o dată.');
  }
  await showState(refusal);
  fileButton.disabled = false;
}

function showSettings(open) {
  document.getElementById('search').hidden = open;
  document.getElementById('settings').hidden = !open;
}

document.getElementById('columns').textContent = Object.values(COLUMNS).join(', ');
document.getElementById('open-settings').addEventListener('click', () => {
  showSettings(true);
  document.getElementById('close-settings').focus();
  showState();
});
document.getElementById('close-settings').addEventListener('click', () => {
  showSettings(false);
  input.focus(); // ready for the next scan
});
fillBox.addEventListener('change', () => chrome.storage.local.set({ fillInventory: fillBox.checked }));
fileButton.addEventListener('click', () => fileInput.click());
fileInput.addEventListener('change', () => {
  const [file] = fileInput.files;
  fileInput.value = ''; // so that the same file, once corrected, can be chosen again
  if (file)
    attach(file);
});
