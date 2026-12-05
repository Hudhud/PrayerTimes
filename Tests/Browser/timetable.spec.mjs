import { expect, test } from '@playwright/test';
import { once } from 'node:events';
import { createServer, request as httpRequest } from 'node:http';
import { request as httpsRequest } from 'node:https';

const search = page => page.getByRole('combobox', { name: 'By eller postnummer' });
const openPicker = page => page.getByRole('button', { name: 'Skift sted', exact: true }).click();

test('compact place picker opens with focus and closes with Escape', async ({ page, isMobile }) => {
    if (isMobile) {
        await page.setViewportSize({ width: 320, height: 720 });
    }
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await page.goto('/');
    const toggle = page.getByRole('button', { name: 'Skift sted', exact: true });
    await expect(toggle).toHaveAttribute('aria-expanded', 'false');
    await expect(search(page)).toBeHidden();
    await expect(page.getByText('Standardsted', { exact: true })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Brug min placering', exact: true })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Næste bøn', exact: true })).toBeInViewport();
    if (isMobile) {
        await toggle.tap();
        await expect(search(page)).toBeVisible();
        await expect(search(page)).not.toBeFocused();
        await page.getByRole('button', { name: 'Luk stedvælger', exact: true }).tap();
    }
    await page.evaluate(() => {
        const styles = document.documentElement.style;
        styles.fontSize = '200%';
        styles.fontFamily = '"DejaVu Sans", system-ui, sans-serif';
    });
    await toggle.press('Enter');
    await expect(search(page)).toBeFocused();
    const panel = page.locator('#place-picker-panel');
    await expect(panel).toHaveCSS('animation-name', 'none');
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(page.viewportSize().width);
    await search(page).press('Escape');
    await expect(toggle).toBeFocused();
    await expect(search(page)).toBeHidden();
});

test('search by postcode and return to a recent place', async ({ page }) => {
    await page.goto('/');
    await openPicker(page);
    await search(page).fill('8000');
    await expect(page.getByRole('option', { name: /8000 Aarhus C/ })).toBeVisible();
    await search(page).press('ArrowDown');
    await search(page).press('Enter');
    await expect(page).toHaveURL(/\/post-8000$/);
    await expect(page.getByRole('heading', { level: 1 })).toContainText('8000 Aarhus C');
    await expect(page.getByText('Standardsted', { exact: true })).toBeHidden();
    await expect(page.getByRole('button', { name: 'Brug min placering', exact: true })).toBeHidden();

    await openPicker(page);
    await search(page).focus();
    await expect(page.getByRole('listbox', { name: 'Senest brugte steder' })).toBeVisible();
    await page.getByRole('option', { name: 'København' }).click();
    await expect(page).toHaveURL(/\/koebenhavn$/);
});

test('a one-result search also works without JavaScript', async ({ browser }) => {
    const context = await browser.newContext({ javaScriptEnabled: false });
    try {
        const page = await context.newPage();
        await page.goto('/');
        await page.getByRole('link', { name: 'Skift sted' }).click();
        await page.getByRole('searchbox', { name: 'By eller postnummer' }).fill('6700');
        await page.getByRole('button', { name: 'Søg', exact: true }).click();
        await expect(page).toHaveURL(/\/post-6700$/);
    } finally {
        await context.close();
    }
});

test('a spelling suggestion requires an explicit choice', async ({ page }) => {
    await page.goto('/');
    await openPicker(page);
    await search(page).fill('Købenahvn');
    const suggestions = page.getByRole('listbox', { name: 'Mente du?' });
    await expect(suggestions.getByRole('option', { name: /København/ }).first()).toBeVisible();
    await expect(page.locator('.place-search-status')).toHaveText('Mente du?');
    await search(page).press('Enter');
    await expect(page).toHaveURL(/\/steder\?q=/);
    await expect(page.getByRole('heading', { name: 'Mente du?' })).toBeVisible();
    await page.getByRole('link', { name: 'København', exact: true }).click();
    await expect(page).toHaveURL(/\/koebenhavn$/);
});

test('English spelling suggestions are announced and can be corrected by keyboard', async ({ page }) => {
    await page.goto('/en/');
    await page.getByRole('button', { name: 'Change location' }).press('Enter');
    const input = page.getByRole('combobox', { name: 'City or Danish postcode' });
    await input.fill('Købenahvn');
    const suggestions = page.getByRole('listbox', { name: 'Did you mean?' });
    await expect(suggestions.getByRole('option', { name: /København/ }).first()).toBeVisible();
    await expect(page.locator('.place-search-status')).toHaveText('Did you mean?');
    await input.press('Escape');
    await expect(suggestions).toBeHidden();
    await expect(input).toBeFocused();
    await expect(input).toHaveValue('Købenahvn');
    await input.fill('København');
    const regularSuggestions = page.getByRole('listbox', { name: 'Suggested places' });
    await expect(regularSuggestions.getByRole('option', { name: /^København(?: |$)/ }).first()).toBeVisible();
    await input.press('ArrowDown');
    await expect(input).toHaveAttribute('aria-activedescendant', /^place-option-/);
    await input.press('Enter');
    await expect(page).toHaveURL(/\/en\/koebenhavn$/);
});

test('calculation and calendar fields have discernible boundaries and keyboard focus', async ({ page, browserName }) => {
    async function checkBoundary(field) {
        await expect(field).toBeVisible();
        const ratios = await field.evaluate(element => {
            const luminance = color => {
                const [red, green, blue] = color.match(/[\d.]+/g).map(component => {
                    const channel = Number(component) / 255;
                    return channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4;
                });
                return red * 0.2126 + green * 0.7152 + blue * 0.0722;
            };
            const style = getComputedStyle(element);
            let parent = element.parentElement;
            while (getComputedStyle(parent).backgroundColor === 'rgba(0, 0, 0, 0)') {
                parent = parent.parentElement;
            }
            const border = luminance(style.borderTopColor);
            return [style.backgroundColor, getComputedStyle(parent).backgroundColor].map(color => {
                const adjacent = luminance(color);
                return (Math.max(border, adjacent) + 0.05) / (Math.min(border, adjacent) + 0.05);
            });
        });
        expect(Math.min(...ratios)).toBeGreaterThanOrEqual(3);
    }

    await page.goto('/en/settings');
    const angle = page.locator('.angle-fields input').first();
    await checkBoundary(angle);
    await page.goto('/en/koebenhavn');
    await page.locator('.calendar-date-trigger').press('Enter');
    const dialog = page.getByRole('dialog', { name: 'Choose date' });
    for (const field of await dialog.locator('select, input').all()) {
        await checkBoundary(field);
    }
    const month = dialog.getByLabel('Month');
    await expect(month).toBeFocused();
    await expect(month).toHaveCSS('outline-color', 'rgb(255, 218, 135)');
    if (browserName === 'chromium') {
        await page.emulateMedia({ forcedColors: 'active' });
        await expect(month).toHaveCSS('outline-style', 'solid');
        await expect(month).toHaveCSS('border-top-style', 'solid');
    }
});

test('location opens and refreshes the nearby timetable, then respects a manual choice', async ({ page }) => {
    await page.addInitScript(() => {
        Object.defineProperty(navigator, 'geolocation', {
            value: {
                getCurrentPosition: success => {
                    const coords = localStorage.getItem('mock-moved') === 'yes'
                        ? { latitude: 55.403756, longitude: 10.40237, accuracy: 30 }
                        : { latitude: 56.162939, longitude: 10.203921, accuracy: 30 };
                    success({ coords });
                }
            }
        });
        Object.defineProperty(navigator, 'permissions', {
            value: { query: async () => ({ state: 'granted' }) }
        });
    });
    await page.goto('/');
    await openPicker(page);
    await page.getByRole('button', { name: 'Brug min placering' }).click();
    await expect(page).toHaveURL(/\/aarhus$/);
    await expect(page.getByText('Automatisk valgt', { exact: true })).toBeVisible();
    await openPicker(page);
    await expect(page.getByRole('button', { name: 'Stop automatisk placering' })).toBeVisible();
    await page.evaluate(() => {
        const preference = JSON.parse(localStorage.getItem('salahtimes-auto-location'));
        preference.checkedAt = 0;
        localStorage.setItem('salahtimes-auto-location', JSON.stringify(preference));
        localStorage.setItem('mock-moved', 'yes');
    });
    await page.reload();
    await expect(page).toHaveURL(/\/odense$/);
    await expect(page.getByText('Automatisk valgt', { exact: true })).toBeVisible();
    await openPicker(page);
    await expect(page.getByRole('button', { name: 'Stop automatisk placering' })).toBeVisible();
    await search(page).fill('6700');
    await page.getByRole('option', { name: /6700 Esbjerg/ }).click();
    await expect(page).toHaveURL(/\/post-6700$/);
    await expect(page.getByText('Automatisk valgt', { exact: true })).toBeHidden();
    await openPicker(page);
    await expect(page.getByRole('button', { name: 'Brug min placering' })).toBeVisible();
});

test('an imprecise automatic location keeps the current place until confirmed', async ({ page }) => {
    await page.addInitScript(() => {
        localStorage.setItem('salahtimes-auto-location', JSON.stringify({ placeId: 'koebenhavn', checkedAt: 0 }));
        Object.defineProperty(navigator, 'geolocation', {
            value: { getCurrentPosition: success => success({
                coords: { latitude: 56.162939, longitude: 10.203921, accuracy: 4500 }
            }) }
        });
        Object.defineProperty(navigator, 'permissions', {
            value: { query: async () => ({ state: 'granted' }) }
        });
    });

    await page.goto('/koebenhavn');
    const suggestion = page.getByRole('button', { name: 'Vælg Aarhus' });
    await expect(suggestion).toBeVisible();
    await expect(page.getByRole('heading', { level: 1 })).toContainText('København');
    await expect(page).toHaveURL(/\/koebenhavn$/);
    await suggestion.click();
    await expect(page).toHaveURL(/\/aarhus$/);
    await expect(page.getByText('Automatisk valgt', { exact: true })).toBeHidden();
});

test('the first-visit location shortcut keeps search usable when permission is denied', async ({ page }) => {
    await page.addInitScript(() => {
        Object.defineProperty(navigator, 'geolocation', {
            value: { getCurrentPosition: (success, failure) => failure({ code: 1 }) }
        });
    });
    await page.goto('/');
    await page.getByRole('button', { name: 'Brug min placering' }).click();
    await expect(page.getByText(/Browseren giver ikke adgang/)).toBeVisible();
    await search(page).fill('Viby Aarhus');
    await expect(page.getByRole('option', { name: /Viby Aarhus Kommune/ })).toBeVisible();
});

test('a slow place search announces its status and keeps keyboard focus', async ({ page }) => {
    let releaseResponse;
    const pendingResponse = new Promise(resolve => { releaseResponse = resolve; });
    await page.route('**/steder/forslag?*', async route => {
        await pendingResponse;
        await route.continue();
    });

    await page.goto('/');
    await openPicker(page);
    await search(page).fill('Viby');
    const status = page.locator('.place-search-status');
    try {
        await expect(status).toHaveText('Søger efter steder…');
        await expect(status).not.toHaveClass(/visually-hidden/);
        await expect(search(page)).toBeFocused();
    } finally {
        releaseResponse();
    }

    await expect(page.getByRole('option', { name: /Viby Aarhus Kommune/ })).toBeVisible();
    await expect(status).toHaveClass(/visually-hidden/);
    await expect(search(page)).toBeFocused();
});

test('the public location catalog is compressed and keeps its entries', async ({ request }) => {
    const response = await request.get('/data/prayer-places.json', {
        headers: { 'accept-encoding': 'gzip' }
    });
    expect(response.ok()).toBeTruthy();
    expect(response.headers()['content-encoding']).toBe('gzip');
    expect(await response.json()).toContainEqual(expect.objectContaining({ id: 'aarhus', name: 'Aarhus' }));
});

test('shared month, mobile calendar, method and calendar export', async ({ page, isMobile }) => {
    if (isMobile) {
        await page.setViewportSize({ width: 320, height: 720 });
    }
    await page.goto('/koebenhavn?month=2026-06&week=2026-06-21');
    await expect(page.getByRole('heading', { name: 'juni 2026', exact: true })).toBeVisible();
    if (isMobile) {
        await expect(page.getByRole('table')).toBeHidden();
        const brightNight = page.locator('details[data-calendar-date="2026-06-21"] .prayer-list');
        await expect(brightNight).toBeVisible();
        for (const prayer of ['Fajr', 'Isha']) {
            const entry = brightNight.locator('div').filter({ has: page.getByText(prayer, { exact: true }) });
            await expect(entry).toContainText('Solens vinkel nås ikke.');
            await expect(entry.getByRole('link', { name: 'Læs om lyse nætter' })).toHaveAttribute('href', '/beregning#lyse-naetter');
        }
        expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(page.viewportSize().width);
    } else {
        await expect(page.getByRole('table')).toBeVisible();
    }
    await page.getByRole('button', { name: 'Vis Hanafi' }).click();
    await expect(page.getByRole('button', { name: 'Vis standard' })).toBeVisible();
    await expect(page.getByRole('link', { name: 'Hent kalenderfil' })).toBeHidden();
    await page.getByText('Udskriv og eksportér', { exact: true }).click();
    const url = await page.getByRole('link', { name: 'Hent kalenderfil' }).getAttribute('href');
    const exported = await page.request.get(url);
    expect(exported.ok()).toBeTruthy();
    expect(exported.headers()['content-type']).toContain('text/calendar');
    const ics = await exported.text();
    expect(ics).toContain('UID:koebenhavn-2026-06-21-asr@salahtimes.dk');
    expect(ics).not.toContain('UID:koebenhavn-2026-06-21-fajr@salahtimes.dk');
    await page.emulateMedia({ media: 'print' });
    await expect(page.getByRole('table')).toBeVisible();
    await expect(page.getByRole('link', { name: 'Hent kalenderfil' })).toBeHidden();
    await page.emulateMedia({ media: 'screen' });
    await page.getByRole('contentinfo').getByRole('link', { name: 'Dansk lokal tid og beregningsmetode' }).click();
    await expect(page.getByRole('heading', { name: 'Sådan beregnes bønnetiderne' })).toBeVisible();
});

test('polar-night timetable dashes explain the missing sunrise and sunset in both languages', async ({ page, isMobile }) => {
    for (const [prefix, noSunrise, noSunset, policy] of [
        ['', 'Ingen solopgang', 'Ingen solnedgang', 'også hvis solen når den valgte vinkel'],
        ['/en', 'No sunrise', 'No sunset', 'even if the sun reaches the selected angle']
    ]) {
        await page.goto(`${prefix}/city-3133895?month=2026-12&week=2026-12-21`);
        const date = page.locator(`${isMobile ? 'details' : 'tr'}[data-calendar-date="2026-12-21"]`);
        for (const [prayer, column, reason] of [['Fajr', 0, noSunrise], ['Isha', 5, noSunset]]) {
            const value = isMobile
                ? date.locator('.prayer-list > div').filter({ has: page.getByText(prayer, { exact: true }) }).locator('dd')
                : date.locator('td').nth(column);
            await expect(value).toContainText('- -');
            const explanation = value.getByText(reason, { exact: !isMobile });
            await expect(explanation).toBeVisible();
            await expect(explanation).not.toHaveClass(/visually-hidden/);
            await expect(value).not.toContainText(/\b\d{2}:\d{2}\b/);
        }
        const method = await page.locator('.calendar-note a').getAttribute('href');
        await page.goto(method);
        await expect(page.locator('#lyse-naetter + p')).toContainText(policy);
    }
});

test('Fajr and Isha angles can be edited only in Settings and apply to the calendar and export', async ({ page, isMobile }) => {
    const timetable = '/koebenhavn?month=2026-06&week=2026-06-21';
    await page.goto(timetable);
    const date = page.locator(`${isMobile ? 'details' : 'tr'}[data-calendar-date="2026-06-21"]`);
    await expect(date).toContainText('lyse nætter', { ignoreCase: true });
    await expect(page.getByLabel('Fajr (°)')).toHaveCount(0);
    await expect(page.getByLabel('Isha (°)')).toHaveCount(0);

    await page.getByRole('link', { name: 'Dansk lokal tid og beregningsmetode' }).click();
    await expect(page.getByLabel('Fajr (°)')).toHaveCount(0);
    await page.getByRole('link', { name: 'Skift vinkler i indstillinger' }).click();
    await expect(page).toHaveURL(/\/indstillinger#fajr-isha$/);
    const settings = page.getByRole('region', { name: 'Beregning', exact: true });
    await settings.getByLabel('Fajr (°)').fill('5,5');
    await settings.getByLabel('Isha (°)').fill('6.5');
    await settings.getByRole('button', { name: 'Gem vinkler' }).click();
    await expect(settings.getByLabel('Fajr (°)')).toHaveValue('5,5');
    await expect(settings.getByLabel('Isha (°)')).toHaveValue('6,5');
    await page.goto(timetable);
    await expect(date).not.toContainText('lyse nætter', { ignoreCase: true });
    await expect(page.locator('[data-current-place="koebenhavn"]')).toHaveAttribute('data-angles', '5.5:6.5');

    const refreshUrl = await page.locator('[data-refresh-url]').getAttribute('data-refresh-url');
    const refresh = await page.request.get(refreshUrl);
    expect(await refresh.text()).toContain('data-angles="5.5:6.5"');

    await page.getByText('Udskriv og eksportér', { exact: true }).click();
    const exportUrl = await page.getByRole('link', { name: 'Hent kalenderfil' }).getAttribute('href');
    const exported = await page.request.get(exportUrl);
    expect(exported.ok()).toBeTruthy();
    const ics = await exported.text();
    expect(ics).toContain('UID:koebenhavn-2026-06-21-fajr@salahtimes.dk');
    expect(ics).toContain('UID:koebenhavn-2026-06-21-isha@salahtimes.dk');

    await page.getByRole('link', { name: 'Indstillinger', exact: true }).click();
    await settings.getByRole('button', { name: 'Nulstil til 18° og 17°' }).click();
    await expect(settings.getByLabel('Fajr (°)')).toHaveValue('18');
    await expect(settings.getByLabel('Isha (°)')).toHaveValue('17');
    await page.goto(timetable);
    await expect(date).toContainText('lyse nætter', { ignoreCase: true });
});

test('the month heading opens a date picker and jumps directly to the chosen day', async ({ page, isMobile }) => {
    await page.setViewportSize({ width: isMobile ? 388 : 1164, height: 800 });
    await page.goto('/post-5000?month=2026-11#month-title');
    const trigger = page.getByRole('button', { name: 'november 2026', exact: true });
    const dialog = page.getByRole('dialog', { name: 'Vælg dato' });
    await trigger.click();
    await expect(dialog.getByLabel('Måned')).toBeFocused();
    await dialog.getByRole('button', { name: 'Annuller' }).click();
    await expect(dialog).toBeHidden();
    await expect(trigger).toBeFocused();

    await trigger.click();
    await dialog.getByLabel('År').fill('2028');
    await dialog.getByLabel('Måned').selectOption('2');
    await dialog.getByLabel('Dag').selectOption('29');
    await dialog.getByLabel('År').fill('2027');
    await expect(dialog.getByLabel('Dag')).toHaveValue('28');
    await dialog.getByLabel('Måned').selectOption('6');
    await dialog.getByLabel('Dag').selectOption('21');
    await dialog.getByRole('button', { name: 'Vis bønnetider' }).click();

    await expect(page).toHaveURL(/\/post-5000\?month=2027-06&week=2027-06-21#calendar-selection$/);
    await expect(page.getByRole('heading', { name: 'juni 2027', exact: true })).toBeVisible();
    if (isMobile) {
        const day = page.locator('details[data-calendar-date="2027-06-21"]');
        await expect(day.locator('summary')).toBeFocused();
        await expect(day.locator('.prayer-list')).toBeInViewport();
        await expect(day.getByRole('link', { name: 'Læs om lyse nætter' })).toHaveCount(2);
        await expect(page.locator('.calendar-place')).toContainText('Odense C');
        await expect.poll(() => day.locator('summary').evaluate(summary =>
            summary.getBoundingClientRect().top >= document.querySelector('.calendar-header').getBoundingClientRect().bottom
        )).toBeTruthy();
    } else {
        const row = page.locator('tr[data-calendar-date="2027-06-21"]');
        await expect(row).toBeFocused();
        await expect(row).toBeInViewport();
        await expect(page.getByRole('columnheader', { name: 'Fajr' })).toBeInViewport();
    }
});

test('opening the next day keeps its date below the sticky calendar controls', async ({ page, isMobile }) => {
    test.skip(!isMobile, 'The desktop calendar uses a month table.');
    await page.setViewportSize({ width: 388, height: 800 });
    await page.goto('/post-5000?month=2026-11&week=2026-11-24#calendar-selection');
    const day = page.locator('details[data-calendar-date="2026-11-25"]');
    const summary = day.locator('summary');
    await summary.evaluate(element => element.scrollIntoView({ block: 'start' }));
    await summary.click();
    await expect(day.locator('.prayer-list')).toBeInViewport();
    await expect.poll(() => summary.evaluate(element =>
        element.getBoundingClientRect().top >= document.querySelector('.calendar-header').getBoundingClientRect().bottom
    )).toBeTruthy();
});

test('the mobile calendar link opens today and keeps the location and month controls in view', async ({ page, isMobile }) => {
    test.skip(!isMobile, 'The desktop calendar uses a month table.');
    await page.setViewportSize({ width: 320, height: 720 });
    await page.goto('/aarhus');
    const calendar = page.getByRole('region', { name: 'Bønnekalender' });
    const today = calendar.locator('.month-day.current-day');

    await today.locator('summary').click();
    await expect(today.locator('.prayer-list')).toBeHidden();
    await page.getByRole('link', { name: 'Kalender' }).click();

    await expect(page).toHaveURL(/\/aarhus#week-today$/);
    await expect(today.locator('.prayer-list')).toBeInViewport();
    await expect(calendar.locator('.calendar-place')).toHaveText('Aarhus');
    await expect(calendar.locator('.calendar-place')).toBeInViewport();
    await expect(calendar.getByRole('link', { name: 'Næste måned' })).toBeInViewport();
    await expect.poll(() => page.evaluate(() =>
        document.querySelector('.month-day.current-day').getBoundingClientRect().top >=
        document.querySelector('.calendar-header').getBoundingClientRect().bottom)).toBeTruthy();
});

test('jumping to today again replaces the carried date while the fragment stays the same', async ({ page, isMobile }) => {
    test.skip(!isMobile, 'The desktop calendar has no day disclosures.');
    await page.setViewportSize({ width: 320, height: 720 });
    await page.goto('/aarhus');
    const jumpToToday = page.getByRole('link', { name: 'Hop til i dag' });
    const today = page.locator('#week-today');
    const todayDate = await today.getAttribute('data-calendar-date');
    await jumpToToday.click();
    await expect(page).toHaveURL('/aarhus#week-today');

    const otherDay = page.locator(`details[data-calendar-date]:not([data-calendar-date="${todayDate}"])`).first();
    const otherDate = await otherDay.getAttribute('data-calendar-date');
    const summary = otherDay.locator('summary');
    await summary.evaluate(element => element.scrollIntoView({ block: 'start' }));
    await summary.click();
    const language = page.getByRole('link', { name: 'English', exact: true });
    await expect(language).toHaveAttribute('href', new RegExp(otherDate));
    await expect(page).toHaveURL('/aarhus#week-today');

    await jumpToToday.click();
    await expect(today).toHaveJSProperty('open', true);
    await language.click();
    await expect(page).toHaveURL(`/en/aarhus?month=${todayDate.slice(0, 7)}&week=${todayDate}#calendar-selection`);
});

test('on a narrow screen, the whole month is browsable and today is one tap away', async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 720 });
    await page.goto('/koebenhavn?month=2025-12#month-title');
    const days = page.locator('.month-day');
    await expect(page.getByRole('heading', { name: 'december 2025', exact: true })).toBeVisible();
    await expect(days).toHaveCount(31);
    const first = days.first();
    const last = days.last();
    await expect(first.locator('summary time')).toHaveAttribute('datetime', '2025-12-01');
    await expect(last.locator('summary time')).toHaveAttribute('datetime', '2025-12-31');
    await expect(first.locator('.prayer-list')).toBeHidden();
    await first.locator('summary').press('Enter');
    await expect(first.locator('.prayer-list time')).toHaveCount(5);
    await expect(first.locator('.sunrise time')).toBeVisible();
    await last.locator('summary').click();
    await expect(last.locator('.prayer-list')).toBeVisible();
    await expect(first.locator('.prayer-list')).toBeHidden();

    await page.getByRole('link', { name: 'Næste måned' }).click();
    await expect(page).toHaveURL(/month=2026-01#month-title$/);
    await expect(page.getByRole('heading', { name: 'januar 2026', exact: true })).toBeVisible();
    await page.getByRole('link', { name: 'Forrige måned' }).click();
    await expect(page).toHaveURL(/month=2025-12#month-title$/);
    await page.getByRole('link', { name: 'Hop til i dag' }).click();
    await expect(page).toHaveURL(/\/koebenhavn#week-today$/);
    const date = await page.locator('.today').getAttribute('data-today');
    const current = days.filter({ has: page.locator(`summary time[datetime="${date}"]`) });
    await expect(current.locator('[data-today-label]')).toBeVisible();
    await expect(current.locator('.prayer-list')).toBeVisible();
    await current.locator('summary').click();
    await expect(current.locator('.prayer-list')).toBeHidden();
    await page.getByRole('link', { name: 'Hop til i dag' }).click();
    await expect(current.locator('.prayer-list')).toBeVisible();
});

test('live timetable refresh keeps the next prayer above today’s date and preserves the active search', async ({ page }) => {
    await page.route('/', async route => {
        const response = await route.fetch();
        const body = await response.text();
        const renderedAt = body.match(/data-rendered-at="([^"]+)"/)[1];
        const refreshAt = new Date(Date.parse(renderedAt.replace('&#x2B;', '+')) + 1000).toISOString();
        await route.fulfill({ response, body: body.replace(/data-refresh-at="[^"]+"/, `data-refresh-at="${refreshAt}"`) });
    }, { times: 1 });
    await page.route('**/koebenhavn/i-dag?asr=standard&angles=*', async route => {
        const response = await route.fetch();
        const body = (await response.text()).replace(/(<h2 tabindex="-1">)[^<]+(<\/h2>)/, '$1Næste bøn opdateret$2');
        await route.fulfill({ response, body });
    }, { times: 1 });

    await page.goto('/');
    await openPicker(page);
    await search(page).fill('Viby');
    await expect(page.getByRole('heading', { name: 'Næste bøn opdateret' })).toBeVisible();
    const [card, date] = await Promise.all([
        page.locator('[data-next-prayer]').boundingBox(),
        page.locator('.today-context time').boundingBox()
    ]);
    expect(card.y + card.height).toBeLessThan(date.y);
    await expect(search(page)).toBeFocused();
    await expect(search(page)).toHaveValue('Viby');
});

async function checkCountdown(page, hidden = false) {
    if (hidden) {
        await page.emulateMedia({ reducedMotion: 'reduce' });
    }
    await page.clock.install({ time: new Date('2026-11-29T14:59:00Z') });
    await page.clock.pauseAt(new Date('2026-11-29T15:00:00Z'));

    async function servePrayer(route, renderedAt, startsAt, name, localTime) {
        const response = await route.fetch();
        const original = await response.text();
        const toggle = original.match(/<button[^>]*data-countdown-toggle[^>]*>[\s\S]*?<\/button>/)?.[0] ?? '';
        const body = original
            .replace(/data-today="[^"]+"/, 'data-today="2026-11-29"')
            .replace(/data-rendered-at="[^"]+"/, `data-rendered-at="${renderedAt}"`)
            .replace(/data-refresh-at="[^"]+"/, `data-refresh-at="${startsAt}"`)
            .replace(/data-midnight="[^"]+"/, 'data-midnight="2026-11-29T23:00:00Z"')
            .replace(/<div class="next-prayer" data-next-prayer>[\s\S]+?(?=<p class="today-context">)/, `
                <div class="next-prayer" data-next-prayer>
                    <div><h2 tabindex="-1">Næste bøn</h2>
                        <p class="next-prayer-title" data-next-prayer-label>
                            <span>${name}</span> <time datetime="${startsAt}">${localTime}</time>
                        </p>
                        <p class="next-countdown" data-prayer-countdown role="timer" aria-label="Tid til næste bøn" hidden></p>
                        ${toggle}
                    </div>
                </div>`);
        await route.fulfill({ response, body });
    }

    await page.route('**/koebenhavn', route =>
        servePrayer(route, '2026-11-29T12:00:00Z', '2026-11-29T13:01:02+01:00', 'Dhuhr', '13:01'));
    let refreshes = 0;
    await page.route('**/koebenhavn/i-dag?asr=standard&angles=*', route => {
        refreshes++;
        const renderedAt = refreshes === 1 ? '2026-11-29T12:01:03Z' : '2026-11-29T12:02:03Z';
        return servePrayer(route, renderedAt, '2026-11-29T14:05:03+01:00', 'Asr', '14:05');
    });

    await page.goto('/koebenhavn');
    const countdown = page.getByRole('timer', { name: 'Tid til næste bøn' });
    await expect(countdown).toHaveText('Om 1 min. 2 sek.');
    const name = page.locator('.next-prayer-title span');
    const time = page.locator('.next-prayer-title time');
    await expect(time).toHaveText('13:01');
    await expect(time).toHaveCSS('font-size', await name.evaluate(element => getComputedStyle(element).fontSize));
    await expect(time).toHaveCSS('font-weight', await name.evaluate(element => getComputedStyle(element).fontWeight));
    const [nameBox, timeBox, countdownBox] = await Promise.all([name.boundingBox(), time.boundingBox(), countdown.boundingBox()]);
    expect(timeBox.y).toBe(nameBox.y);
    expect(timeBox.x).toBeGreaterThan(nameBox.x + nameBox.width);
    expect(countdownBox.y).toBeGreaterThan(timeBox.y + timeBox.height);
    const hide = page.getByRole('button', { name: 'Skjul nedtælling' });
    const show = page.getByRole('button', { name: 'Vis nedtælling' });
    if (hidden) {
        await hide.press('Enter');
        await expect(show).toBeFocused();
        await expect(countdown).toBeHidden();
        await expect(time).toHaveText('13:01');
    }
    await page.clock.setSystemTime(new Date('2026-11-28T12:00:00Z'));
    await page.clock.fastForward(1000);
    await expect(page.locator('[data-prayer-countdown]')).toHaveText(hidden ? 'Om 1 min. 2 sek.' : 'Om 1 min. 1 sek.');
    await page.clock.fastForward(61000);
    if (!hidden) {
        await expect(countdown).toHaveText('Tiden er inde');
    }
    expect(refreshes).toBe(0);
    await page.clock.fastForward(1000);
    if (hidden) {
        await expect(time).toHaveText('14:05');
        await expect(time).toBeVisible();
        await expect(show).toBeFocused();
        await expect(countdown).toBeHidden();
        await show.press('Enter');
        await expect(hide).toBeFocused();
    }
    await expect(countdown).toHaveText('Om 1 t. 4 min. 0 sek.');
    await expect(page.locator('[data-prayer-announcement]')).toHaveText('Næste bøn Asr 14:05');
    expect(refreshes).toBe(1);
    await page.evaluate(() => window.dispatchEvent(new PageTransitionEvent('pageshow', { persisted: true })));
    await expect(countdown).toHaveText('Om 1 t. 3 min. 0 sek.');
    expect(refreshes).toBe(2);
}

test('the next prayer counts down to its server time despite browser clock changes', async ({ page }) => {
    await checkCountdown(page);
});

test('the countdown can stay hidden across prayers and be shown again', async ({ page }) => {
    await checkCountdown(page, true);
});

test('the countdown preference stays in effect on a new page in either language', async ({ page }) => {
    await page.goto('/en/koebenhavn');
    await page.getByRole('button', { name: 'Hide countdown' }).click();
    await expect(page.getByRole('button', { name: 'Show countdown' })).toBeVisible();
    await page.goto('/koebenhavn');
    await expect(page.getByRole('button', { name: 'Vis nedtælling' })).toBeVisible();
    await expect(page.getByRole('timer')).toBeHidden();
    await expect(page.locator('.next-prayer-title time')).toBeVisible();
});

test('a 503 keeps today’s times and retry only accepts the selected Asr method', async ({ page }) => {
    await page.route('**/koebenhavn', async route => {
        const response = await route.fetch();
        const body = (await response.text()).replace(/data-refresh-at="[^"]+"/, 'data-refresh-at="2000-01-01T00:00:00Z"');
        await route.fulfill({ response, body });
    });
    let attempt = 0;
    await page.route('**/koebenhavn/i-dag?asr=standard&angles=*', async route => {
        const response = await route.fetch();
        const body = await response.text();
        attempt++;
        if (attempt === 1) {
            await route.fulfill({ response, status: 503, body: body.replace(/<dl class="prayer-list">[\s\S]*?<\/dl>/, '') });
        } else if (attempt === 2) {
            await route.fulfill({ response, body: body.replace('data-asr-method="standard"', 'data-asr-method="hanafi"') });
        } else {
            await route.fulfill({ response, body });
        }
    });

    await page.goto('/koebenhavn');
    const times = page.locator('.today .prayer-list dd:not(.ongoing-reading) time');
    const originalTimes = await times.allTextContents();
    expect(originalTimes.length).toBeGreaterThan(0);
    const retry = page.getByRole('link', { name: 'Prøv igen', exact: true });
    await expect(page.getByText(/Du ser de senest hentede tider for i dag/)).toBeVisible();
    await expect(times).toHaveText(originalTimes);
    const mismatch = page.waitForResponse(response => response.url().includes('/i-dag?'));
    await retry.click();
    await mismatch;
    await expect(retry).not.toHaveAttribute('aria-busy');
    await expect(times).toHaveText(originalTimes);
    await expect(retry).toBeVisible();
    await retry.click();
    await expect(retry).toBeHidden();
    await expect(times).toHaveText(originalTimes);
    await expect(page.getByRole('heading', { name: 'Næste bøn' })).toBeVisible();
});

test('at Danish midnight delayed previous-day data cannot make historical times current again', async ({ page }) => {
    await page.clock.install({ time: new Date('2026-11-29T22:59:40Z') });
    await page.clock.pauseAt(new Date('2026-11-29T22:59:45Z'));
    let previousDayHtml;
    await page.route('**/koebenhavn?month=2026-11', async route => {
        const response = await route.fetch();
        const body = (await response.text())
            .replace(/data-today="[^"]+"/, 'data-today="2026-11-29"')
            .replace(/data-rendered-at="[^"]+"/, 'data-rendered-at="2026-11-29T22:59:45Z"')
            .replace(/data-refresh-at="[^"]+"/, 'data-refresh-at="2026-11-29T22:59:46Z"')
            .replace(/data-midnight="[^"]+"/, 'data-midnight="2026-11-29T23:00:00Z"')
            .replace(/(<p class="today-context">[\s\S]*?<time datetime=")[^"]+"[^<]+/,
                (_, prefix) => `${prefix}2026-11-29">søndag 29. november 2026`)
            .replace(/data-current-date="[^"]*"/, 'data-current-date="2026-11-29"')
            .replace(/data-overnight-until="[^"]*"/, 'data-overnight-until="2026-11-29T23:00:15Z"')
            .replace(/<dl class="prayer-list">[\s\S]*?<\/dl>/, `<dl class="prayer-list">
                <div data-prayer-stage="current"><dt>Isha</dt>
                    <dd><time datetime="2026-11-29T17:54:00+01:00">17:54</time>
                    <small class="prayer-stage prayer-stage-current" data-live-stage>Nu</small></dd></div>
                </dl>`);
        previousDayHtml = body;
        await route.fulfill({ response, body });
    });
    let refreshes = 0;
    await page.route('**/koebenhavn/i-dag?asr=standard&angles=*', async route => {
        if (++refreshes === 1) {
            await route.fulfill({ status: 503 });
        } else {
            await route.fulfill({ contentType: 'text/html', body: previousDayHtml });
        }
    });

    await page.goto('/koebenhavn?month=2026-11');
    const dates = page.locator('.today-context time');
    const isha = page.locator('.today .prayer-list > div').filter({ hasText: 'Isha' });
    const current = isha.locator('[data-live-stage]');
    await expect(dates).toHaveAttribute('datetime', '2026-11-29');
    await expect(current).toHaveText('Nu');
    await page.clock.fastForward(3000);
    await expect(page.getByText(/Du ser de senest hentede tider for i dag/)).toBeVisible();
    await page.clock.fastForward(15000);
    await expect.poll(() => refreshes).toBe(2);
    await expect(page.locator('[data-prayer-retry]')).not.toHaveAttribute('aria-busy');
    const historical = page.getByRole('region', { name: 'Historiske bønnetider' });
    await expect(historical.getByText('Historiske bønnetider', { exact: true })).toBeVisible();
    await expect(historical.locator('.prayer-list')).toBeVisible();
    await expect(historical.getByRole('heading', { name: 'Næste bøn' })).toBeHidden();
    await expect(dates).toHaveAttribute('datetime', '2026-11-29');
    await expect(page.locator('.current-day').first()).toHaveAttribute('data-calendar-date', '2026-11-30');
    await expect(page.getByText('Dagens bønnetider kunne ikke hentes.')).toBeVisible();
    await expect(current).toBeVisible();
    await expect(isha).toHaveAttribute('data-prayer-stage', 'current');
    await expect(current).toHaveText('Nu · I går');
    await page.clock.fastForward(12000);
    await expect(current).toBeHidden();
    await expect(isha).not.toHaveAttribute('data-prayer-stage');
    await expect(isha.locator('time')).toHaveText('17:54');
});

test('a current Isha from yesterday gives its tile back to today’s scheduled time at Fajr', async ({ page }) => {
    await page.clock.install({ time: new Date('2026-11-30T04:56:45Z') });
    await page.clock.pauseAt(new Date('2026-11-30T04:56:50Z'));
    await page.route('**/en/koebenhavn', async route => {
        const response = await route.fetch();
        const body = (await response.text())
            .replace(/data-today="[^"]+"/, 'data-today="2026-11-30"')
            .replace(/data-rendered-at="[^"]+"/, 'data-rendered-at="2026-11-30T04:56:50Z"')
            .replace(/data-refresh-at="[^"]+"/, 'data-refresh-at="2026-11-30T04:56:51Z"')
            .replace(/data-midnight="[^"]+"/, 'data-midnight="2026-11-30T23:00:00Z"')
            .replace(/data-current-date="[^"]*"/, 'data-current-date="2026-11-29"')
            .replace(/data-overnight-until="[^"]*"/, 'data-overnight-until="2026-11-30T04:57:00Z"')
            .replace(/<dl class="prayer-list">[\s\S]*?<\/dl>/, `<dl class="prayer-list">
                <div data-prayer-stage="current"><dt>Isha</dt>
                    <dd class="ongoing-reading"><time datetime="2026-11-29T17:54:00+01:00">17:54</time>
                        <small class="prayer-stage prayer-stage-current" data-live-stage>Now · Yesterday</small></dd>
                    <dd class="planned-reading"><span class="planned-day">Today</span>
                        <time datetime="2026-11-30T17:53:00+01:00">17:53</time></dd></div></dl>`);
        await route.fulfill({ response, body });
    });
    await page.route('**/koebenhavn/i-dag?*', route => route.fulfill({ status: 503 }));
    await page.goto('/en/koebenhavn');
    const tile = page.locator('.today .prayer-list > div').filter({ hasText: 'Isha' });
    const ongoing = tile.locator('.ongoing-reading');
    const planned = tile.locator('.planned-reading');
    await expect(ongoing).toHaveText(/17:54\s+Now · Yesterday/);
    await expect(planned).toHaveText(/Today\s+17:53/);
    await page.clock.fastForward(3000);
    await expect(page.locator('[data-prayer-refresh-error]')).toBeVisible();
    await expect(ongoing).toBeVisible();
    await expect(planned.locator('.planned-day')).toBeVisible();
    const highlightedColor = await tile.evaluate(el => getComputedStyle(el).backgroundColor);
    const primarySize = await ongoing.evaluate(el => parseFloat(getComputedStyle(el).fontSize));
    expect(await planned.evaluate(el => parseFloat(getComputedStyle(el).fontSize))).toBeLessThan(primarySize);
    await page.clock.fastForward(7000);
    await expect(ongoing).toBeHidden();
    await expect(planned.locator('.planned-day')).toBeHidden();
    await expect(planned.locator('time')).toBeVisible();
    await expect(tile).not.toHaveAttribute('data-prayer-stage');
    await expect(tile).not.toHaveCSS('background-color', highlightedColor);
    await expect(planned).toHaveCSS('font-size', `${primarySize}px`);
});

test('a saved seven-day plan can be reopened without a connection', async ({ page, context, baseURL }) => {
    // WebKit's Playwright offline switch also blocks its service worker. Disconnect the test origin instead.
    const proxy = createServer((incoming, outgoing) => {
        const target = new URL(incoming.url, baseURL);
        const send = target.protocol === 'https:' ? httpsRequest : httpRequest;
        const upstream = send(target, { method: incoming.method, headers: { ...incoming.headers, host: target.host } }, response => {
            outgoing.writeHead(response.statusCode, response.headers);
            response.pipe(outgoing);
        });
        upstream.on('error', () => outgoing.destroy());
        incoming.pipe(upstream);
    });
    proxy.listen(0, '127.0.0.1');
    await once(proxy, 'listening');
    const origin = `http://127.0.0.1:${proxy.address().port}`;

    try {
        await page.goto(`${origin}/aarhus`);
        await page.getByRole('button', { name: 'Vis Hanafi' }).click();
        await page.getByRole('link', { name: 'Indstillinger', exact: true }).click();
        const angles = page.getByRole('region', { name: 'Beregning', exact: true });
        await angles.getByLabel('Fajr (°)').fill('5,5');
        await angles.getByLabel('Isha (°)').fill('6,5');
        await Promise.all([
            page.waitForResponse(response => response.url() === `${origin}/indstillinger` &&
                response.request().redirectedFrom()?.method() === 'POST'),
            angles.getByRole('button', { name: 'Gem vinkler' }).click()
        ]);
        await page.goto(`${origin}/aarhus`);
        const current = page.locator('.today');
        const now = await current.getAttribute('data-today');
        const asr = await current.locator('.prayer-list > div').filter({ hasText: 'Asr' }).locator('dd:not(.ongoing-reading) time').textContent();
        const background = await page.locator('body').evaluate(body => getComputedStyle(body).backgroundColor);
        await page.getByRole('button', { name: 'Gem 7 dages tider offline' }).click();
        const saved = page.getByRole('link', { name: 'Åbn gemt bønneplan' });
        await expect(saved).toBeVisible();
        const savedPath = await saved.getAttribute('href');
        proxy.close();
        proxy.closeAllConnections();

        const reopened = await context.newPage();
        await reopened.goto(new URL(savedPath, origin).href);
        await expect(reopened.getByRole('heading', { name: 'Offline bønnetider i Aarhus' })).toBeVisible();
        await expect(reopened.getByText('Asr-metode Hanafi')).toBeVisible();
        await expect(reopened.getByText('Fajr 5,5° · Isha 6,5°')).toBeVisible();
        const days = reopened.locator('.offline-plan article');
        await expect(days).toHaveCount(7);
        await expect(days.first().locator('h2 time')).toHaveAttribute('datetime', now);
        await expect(days.first().locator('.prayer-list > div').filter({ hasText: 'Asr' }).locator('time')).toHaveText(asr);
        const dates = await days.locator('h2 time').evaluateAll(times => times.map(time => time.dateTime));
        expect(dates).toEqual(Array.from({ length: 7 }, (_, index) =>
            new Date(Date.parse(now) + index * 86400000).toISOString().slice(0, 10)));
        await expect(reopened.locator('body')).toHaveCSS('background-color', background);
        await reopened.goto(`${origin}/aarhus`);
        await expect(reopened.getByRole('heading', { name: 'Offline bønnetider i Aarhus' })).toBeVisible();
    } finally {
        if (proxy.listening) {
            proxy.close();
            proxy.closeAllConnections();
        }
    }
});

test('the language preference survives navigation and keeps the selected city', async ({ page }) => {
    await page.goto('/koebenhavn');
    await expect(page.locator('html')).toHaveAttribute('lang', 'da');
    await page.getByRole('link', { name: 'English', exact: true }).click();
    await expect(page).toHaveURL(/\/en\/koebenhavn$/);
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Prayer times in København');
    await expect(page.getByRole('heading', { name: 'Next prayer', exact: true })).toBeVisible();

    await page.goto('/');
    await expect(page).toHaveURL(/\/en\/$/);
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Prayer times in København');
    await page.getByRole('link', { name: 'Dansk', exact: true }).click();
    await expect(page).toHaveURL(/\/$/);
    await expect(page.locator('html')).toHaveAttribute('lang', 'da');
});

test('worldwide search opens a local timetable in either language', async ({ page }) => {
    await page.goto('/en/steder');
    await page.getByRole('combobox').fill('Tokyo');
    await page.getByRole('option', { name: /^Tokyo.*Japan/ }).first().click();
    await expect(page).toHaveURL(/\/en\/city-\d+$/);
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Prayer times in Tokyo');
    await expect(page.locator('[data-current-place]')).toHaveAttribute('data-rendered-at', /\+09:00$/);
    const refresh = await page.locator('[data-refresh-url]').getAttribute('data-refresh-url');
    const response = await page.request.get(refresh);
    expect(response.ok()).toBeTruthy();
    expect(await response.text()).toContain('Next prayer');
});

test('both Londons stay distinguishable as a selected day moves across places and languages', async ({ page, isMobile }) => {
    await page.addInitScript(() => {
        Object.defineProperty(navigator, 'geolocation', {
            value: { getCurrentPosition: (success, failure) => failure({ code: 1 }) }
        });
    });
    async function checkMobilePlace(label) {
        for (const width of [320, 390]) {
            await page.setViewportSize({ width, height: 760 });
            await expect(page.locator('.calendar-place')).toHaveText(label);
            expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width);
        }
    }
    if (isMobile) {
        await page.setViewportSize({ width: 320, height: 760 });
    }
    const day = '2026-02-14';
    const selection = `month=2026-02&week=${day}#calendar-selection`;
    await page.goto(`/city-2643743?${selection}`);
    await expect(page.getByRole('heading', { level: 1, name: /London England, United Kingdom/ })).toBeVisible();
    await expect(page.locator('[data-current-place]')).toHaveAttribute('data-time-zone', 'Europe/London');
    if (isMobile) {
        await checkMobilePlace('London · England, United Kingdom');
    }

    await page.getByRole('link', { name: 'English', exact: true }).click();
    await expect(page).toHaveURL(`/en/city-2643743?${selection}`);
    const target = date => page.locator(isMobile ? `details[data-calendar-date="${date}"] summary` : `tr[data-calendar-date="${date}"]`);
    await expect(target(day)).toBeFocused();
    await expect(target(day)).toBeInViewport();

    const chosen = isMobile ? '2026-02-15' : day;
    if (isMobile) {
        await target(chosen).click();
        await expect(page.locator(`details[data-calendar-date="${chosen}"]`)).toHaveAttribute('open', '');
    }
    await page.getByRole('button', { name: 'Change location', exact: true }).press('Enter');
    await page.getByRole('button', { name: 'Use my location', exact: true }).click();
    await expect(page.getByText(/Your browser does not allow location access/)).toBeVisible();
    await page.getByRole('combobox', { name: 'City or Danish postcode' }).fill('London');
    await page.getByRole('option', { name: /London Ontario, Canada/ }).click();
    await expect(page).toHaveURL(`/en/city-6058560?month=2026-02&week=${chosen}#calendar-selection`);
    await expect(page.getByRole('heading', { level: 1, name: /London Ontario, Canada/ })).toBeVisible();
    await expect(page.locator('[data-current-place]')).toHaveAttribute('data-time-zone', 'America/Toronto');
    await expect(target(chosen)).toBeFocused();
    if (isMobile) {
        await checkMobilePlace('London · Ontario, Canada');
    }
});

test('automatic place changes keep a historical date and ignore unrelated URL parameters', async ({ page, isMobile }) => {
    await page.addInitScript(() => {
        if (location.pathname === '/en/aarhus') {
            localStorage.setItem('salahtimes-auto-location', JSON.stringify({ placeId: 'aarhus', checkedAt: 0 }));
        }
        Object.defineProperty(navigator, 'geolocation', {
            value: { getCurrentPosition: success => success({
                coords: { latitude: 35.6895, longitude: 139.69171, accuracy: 30 }
            }) }
        });
        Object.defineProperty(navigator, 'permissions', {
            value: { query: async () => ({ state: 'granted' }) }
        });
    });
    const date = '2026-02-14';
    await page.goto(`/en/aarhus?month=2026-02&week=${date}&unrelated=1#calendar-selection`);
    await expect(page).toHaveURL(`/en/city-1850147?month=2026-02&week=${date}#calendar-selection`);
    await expect(page.locator('[data-current-place]')).toHaveAttribute('data-time-zone', 'Asia/Tokyo');
    await expect(page.locator(isMobile ? `details[data-calendar-date="${date}"] summary` : `tr[data-calendar-date="${date}"]`)).toBeFocused();
});

test('Danish names that also need disambiguation show the selected municipality', async ({ page }) => {
    for (const [id, municipality] of [
        ['sted-2625056', 'Silkeborg Kommune'],
        ['sted-2625057', 'Faaborg-Midtfyn Kommune']
    ]) {
        await page.goto(`/${id}`);
        await expect(page.getByRole('heading', { level: 1, name: `Bønnetider i Abildskov ${municipality}` })).toBeVisible();
    }
});

test('the no-JavaScript place and language links keep a valid calendar selection', async ({ browser, baseURL, isMobile }) => {
    const context = await browser.newContext({ baseURL, javaScriptEnabled: false, viewport: { width: isMobile ? 320 : 1100, height: 720 } });
    try {
        const page = await context.newPage();
        const selection = 'month=2026-02&week=2026-02-14#calendar-selection';
        await page.goto(`/koebenhavn?${selection}`);
        await page.getByRole('link', { name: 'Skift sted', exact: true }).click();
        await page.getByRole('searchbox', { name: 'By eller postnummer' }).fill('6700');
        await page.getByRole('button', { name: 'Søg', exact: true }).click();
        await expect(page).toHaveURL(`/post-6700?${selection}`);
        await expect(page.locator('#calendar-selection')).toHaveCount(1);
        await expect(page.locator('details[data-calendar-date="2026-02-14"]')).toHaveAttribute('open', /^(?:open)?$/);

        await page.getByRole('link', { name: 'English', exact: true }).click();
        await expect(page).toHaveURL(`/en/post-6700?${selection}`);
        await expect(page.locator('#calendar-selection')).toHaveCount(1);
        await page.getByRole('link', { name: 'Change location', exact: true }).click();
        await page.getByRole('searchbox', { name: 'City or Danish postcode' }).fill('London');
        await page.getByRole('button', { name: 'Search', exact: true }).click();
        await page.getByRole('link', { name: 'London Ontario, Canada' }).click();
        await expect(page).toHaveURL(`/en/city-6058560?${selection}`);
    } finally {
        await context.close();
    }
});

test('place navigation drops invalid calendar dates and unsupported fragments', async ({ request }) => {
    const invalidMonth = await request.get('/steder?q=6700&month=9999-12&week=9999-12-01&anchor=unrelated', { maxRedirects: 0 });
    expect(invalidMonth.headers().location).toBe('/post-6700');
    const invalidDay = await request.get('/steder?q=6700&month=2026-02&week=2026-02-30&anchor=calendar-selection', { maxRedirects: 0 });
    expect(invalidDay.headers().location).toBe('/post-6700?month=2026-02#month-title');
    const settings = await request.get('/steder?q=6700&month=2026-02&week=2026-02-14&settings=true', { maxRedirects: 0 });
    expect(settings.headers().location).toBe('/post-6700?settings=True');
});

test('language changes keep the month heading anchor when it was chosen', async ({ page }) => {
    await page.goto('/odense?month=2026-02&week=2026-02-14#month-title');
    await page.getByRole('link', { name: 'English', exact: true }).click();
    await expect(page).toHaveURL('/en/odense?month=2026-02&week=2026-02-14#month-title');
    await expect(page.getByRole('heading', { name: 'February 2026' })).toBeInViewport();
});

test('the timetable stays current until midnight at the selected location', async ({ page }) => {
    const routePattern = '**/en/city-5128581?*';
    await page.clock.setFixedTime(new Date('2026-11-30T23:30:00Z'));
    await page.route(routePattern, async route => {
        const response = await route.fetch();
        const body = (await response.text())
            .replace(/data-today="[^"]+"/, 'data-today="2026-11-30"')
            .replace(/data-rendered-at="[^"]+"/, 'data-rendered-at="2026-11-30T18:30:00-05:00"')
            .replace(/data-midnight="[^"]+"/, 'data-midnight="2026-12-01T00:00:00-05:00"');
        await route.fulfill({ response, body });
    });
    await page.goto('/en/city-5128581?month=2026-11');
    await expect(page.locator('[data-current-place]')).toHaveAttribute('data-time-zone', 'America/New_York');
    await expect(page.getByRole('heading', { name: 'Next prayer', exact: true })).toBeVisible();
    await expect(page.locator('[data-historical-times]')).toBeHidden();
});

test('website settings keep the chosen language and apply to the timetable', async ({ page }) => {
    await page.goto('/');
    await page.getByRole('link', { name: 'Indstillinger', exact: true }).click();
    await expect(page).toHaveURL(/\/indstillinger$/);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Indstillinger');

    await page.getByRole('region', { name: 'Sprog', exact: true }).getByRole('link', { name: 'English' }).click();
    await expect(page).toHaveURL(/\/en\/settings$/);
    await expect(page.locator('html')).toHaveAttribute('lang', 'en');

    const location = page.getByRole('region', { name: 'Location', exact: true });
    await location.getByRole('combobox').fill('Tokyo');
    await location.getByRole('option', { name: /^Tokyo.*Japan/ }).first().click();
    await expect(page).toHaveURL(/\/en\/settings$/);
    await expect(location).toContainText('Tokyo');
    await expect(location).toContainText('Asia/Tokyo');

    const calculation = page.getByRole('region', { name: 'Calculation', exact: true });
    await calculation.getByRole('button', { name: 'Show Hanafi' }).click();
    await expect(calculation.getByRole('button', { name: 'Show Standard' })).toBeVisible();
    await calculation.getByLabel('Fajr (°)').fill('16.5');
    await calculation.getByRole('button', { name: 'Save angles' }).click();
    await expect(calculation.getByLabel('Fajr (°)')).toHaveValue('16.5');

    const privacy = page.getByRole('region', { name: 'Privacy and analytics', exact: true });
    await privacy.getByRole('button', { name: 'Decline' }).click();
    await expect(privacy).toContainText('Declined');
    await expect(page).toHaveURL(/\/en\/settings$/);

    await page.getByRole('link', { name: 'Salah Times', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Prayer times in Tokyo');
    await expect(page.locator('[data-asr-method]')).toHaveAttribute('data-asr-method', 'hanafi');
    await expect(page.locator('[data-angles]')).toHaveAttribute('data-angles', '16.5:17');
});

test('website settings allow automatic location to be started and stopped without leaving', async ({ page, context }) => {
    await context.grantPermissions(['geolocation']);
    await context.setGeolocation({ latitude: 55.4037, longitude: 10.4024, accuracy: 20 });
    await page.goto('/en/settings');

    const location = page.getByRole('region', { name: 'Location', exact: true });
    await location.getByRole('button', { name: 'Use my location' }).click();
    await expect(location).toContainText('Odense');
    await expect(location).toContainText('Selected automatically');
    await expect(page).toHaveURL(/\/en\/settings$/);

    await location.getByRole('button', { name: 'Stop automatic location' }).click();
    await expect(location.getByRole('button', { name: 'Use my location' })).toBeVisible();
    await expect(location.locator('[data-auto-place]')).toBeHidden();
    await expect(location).toContainText('Odense');
});

test('settings explains the start of each prayer in both languages', async ({ page }) => {
    for (const [url, link, signs] of [
        ['/indstillinger', 'Sådan beregnes bønnetiderne', ['langs den østlige horisont', 'hele solskiven', 'aftenskæret er forsvundet']],
        ['/en/settings', 'How prayer times are calculated', ['along the eastern horizon', 'the entire sun', 'evening twilight has faded']]
    ]) {
        await page.goto(url);
        await page.getByRole('link', { name: link, exact: true }).click();
        for (const prayer of ['Fajr', 'Dhuhr', 'Asr', 'Maghrib', 'Isha']) {
            await expect(page.getByRole('heading', { name: prayer, exact: true })).toBeVisible();
        }
        for (const sign of signs) {
            await expect(page.getByText(sign, { exact: false })).toBeVisible();
        }
    }
});

test('signed-out visitors can find support and switch its language', async ({ page }) => {
    await page.goto('/');
    await page.getByRole('contentinfo').getByRole('link', { name: 'Kontakt og support' }).click();
    for (const [path, heading] of [['/support', 'Kontakt og support'], ['/en/support', 'Contact and support']]) {
        await expect(page).toHaveURL(url => url.pathname === path);
        await expect(page.getByRole('heading', { name: heading })).toBeVisible();
        await expect(page.getByRole('link', { name: 'kontakt@salahtimes.dk' })).toHaveAttribute('href', 'mailto:kontakt@salahtimes.dk');
        if (path === '/support') {
            await page.getByRole('link', { name: 'English', exact: true }).click();
        }
    }
});
