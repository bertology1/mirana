/** Puts text on the clipboard. False when Steam's browser refuses both ways. */
export async function copy(text: string, page: Document): Promise<boolean> {
  // First without selecting anything: focusing a text field could bring up Steam's keyboard.
  let given = false;
  const give = (e: ClipboardEvent) => {
    if (!e.clipboardData) return;
    e.clipboardData.setData('text/plain', text);
    e.preventDefault();
    e.stopImmediatePropagation();
    given = true;
  };
  page.addEventListener('copy', give, true);
  try { if (page.execCommand('copy') && given) return true; } catch { /* the other way */ } finally { page.removeEventListener('copy', give, true); }
  try {
    await page.defaultView!.navigator.clipboard.writeText(text);
    return true;
  } catch { return false; }
}
