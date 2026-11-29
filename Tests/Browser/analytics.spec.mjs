import { expect, test } from '@playwright/test';

test.use({ serviceWorkers: 'block' });

async function interceptGoogleTag(context, baseURL) {
    const siteOrigin = new URL(baseURL).origin;
    const requests = [];
    await context.route(url => url.origin !== siteOrigin, async route => {
        const request = route.request();
        const url = new URL(request.url());
        requests.push({ url, referrer: await request.headerValue('referer') });
        if (url.origin === 'https://www.googletagmanager.com' && url.pathname === '/gtag/js') {
            await route.fulfill({ contentType: 'application/javascript', body: '' });
        } else {
            await route.abort();
        }
    });
    return requests;
}

test('a first visit and a declined preference load no measurement tag', async ({ page, context, baseURL }) => {
    const requests = await interceptGoogleTag(context, baseURL);
    await page.goto('/post-8000');
    const prompt = page.getByRole('region', { name: 'Besøgsstatistik' });
    await expect(prompt).toBeVisible();
    expect(requests).toHaveLength(0);

    await prompt.getByRole('button', { name: 'Afvis' }).click();
    await page.waitForLoadState('load');
    await expect(prompt).toBeHidden();
    await page.goto('/en/steder?q=initial-decline-check');
    expect(requests).toHaveLength(0);
});

test('an allowed preference measures broad page categories until withdrawn', async ({ page, context, baseURL }) => {
    const requests = await interceptGoogleTag(context, baseURL);
    const siteOrigin = new URL(baseURL).origin;
    const timetable = '/en/post-8000?month=2026-11';
    await page.goto(timetable);
    await expect(page).toHaveTitle(/8000 Aarhus C/);
    expect(requests).toHaveLength(0);

    await page.getByRole('button', { name: 'Allow' }).click();
    await expect(page.getByRole('region', { name: 'Visitor analytics' })).toBeHidden();
    await page.waitForLoadState('load');
    expect(requests).toHaveLength(1);
    await expectCoarsePageView(page, siteOrigin, requests[0], '/timetable', 'Timetable');

    await page.goto('/steder?q=private-search-check#private-search-fragment', { referer: siteOrigin + timetable });
    expect(await page.evaluate(() => document.referrer)).toContain('/en/post-8000');
    expect(requests).toHaveLength(2);
    await expectCoarsePageView(page, siteOrigin, requests[1], '/place-search', 'Place search');

    await page.goto('/en/city-5128581#private-city-fragment');
    await expect(page).toHaveTitle(/New York/);
    expect(requests).toHaveLength(3);
    await expectCoarsePageView(page, siteOrigin, requests[2], '/timetable', 'Timetable');

    await context.addCookies([
        { name: '_ga', value: 'test-measurement-cookie', url: siteOrigin },
        { name: '_ga_test', value: 'test-session-cookie', url: siteOrigin }
    ]);
    await page.goto('/en/privatliv');
    expect(requests).toHaveLength(4);
    await expectCoarsePageView(page, siteOrigin, requests[3], '/privacy', 'Privacy');
    await page.getByRole('button', { name: 'Decline' }).click();
    await expect(page.getByText('Your choice Declined', { exact: true })).toBeVisible();
    expect((await context.cookies()).filter(cookie => /^_ga($|_)/.test(cookie.name))).toEqual([]);
    await page.goto('/aarhus');
    expect(requests).toHaveLength(4);
});

test('withdrawing consent stops a tag already loaded in another tab', async ({ page, context, baseURL }) => {
    // Exercise the live fallback on browsers without Cookie Store events.
    await context.addInitScript(() => Object.defineProperty(window, 'cookieStore', { value: undefined }));
    const requests = await interceptGoogleTag(context, baseURL);
    await context.addCookies([{ name: 'salahtimes-statistics', value: 'yes', url: baseURL, httpOnly: true }]);
    await page.goto('/en/post-8000');
    const preferences = await context.newPage();
    await preferences.goto('/en/privatliv');
    expect(requests).toHaveLength(2);

    const id = requests[0].url.searchParams.get('id');
    const isStopped = tab => tab.evaluate(id => window[`ga-disable-${id}`] === true, id);
    expect(await isStopped(page)).toBe(false);
    await preferences.getByRole('button', { name: 'Decline' }).click();
    await expect(preferences.getByText('Your choice Declined', { exact: true })).toBeVisible();
    await expect.poll(() => isStopped(page)).toBe(true);
    expect(requests).toHaveLength(2);
    await expect(page).toHaveURL(/\/en\/post-8000$/);

    await preferences.getByRole('button', { name: 'Allow' }).click();
    await expect(preferences.getByText('Your choice Allowed', { exact: true })).toBeVisible();
    await preferences.waitForLoadState('load');
    expect(await isStopped(preferences)).toBe(false);
    expect(await isStopped(page)).toBe(true);
    expect(requests).toHaveLength(3);
});

test('default-off measurement ignores a previously saved allow preference', async ({ page, context }, testInfo) => {
    const { analyticsOffURL } = testInfo.config.metadata;
    test.skip(!analyticsOffURL, 'Provide TEST_ANALYTICS_OFF_URL when using an external test server.');
    const requests = await interceptGoogleTag(context, analyticsOffURL);
    const timetable = new URL('/en/post-8000', analyticsOffURL).href;
    await page.goto(timetable);
    await expect(page.getByRole('region', { name: 'Visitor analytics' })).toBeHidden();

    await context.addCookies([{ name: 'salahtimes-statistics', value: 'yes', url: analyticsOffURL, httpOnly: true }]);
    await page.reload();
    await expect(page).toHaveTitle(/8000 Aarhus C/);
    await expect(page.getByRole('region', { name: 'Visitor analytics' })).toBeHidden();
    expect(await page.evaluate(() => window.dataLayer ?? null)).toBeNull();
    expect(requests).toHaveLength(0);
});

async function expectCoarsePageView(page, origin, request, path, title) {
    const { url, referrer } = request;
    const id = url.searchParams.get('id');
    expect(id).toMatch(/^G-[A-Z0-9]+$/);
    expect(url.origin + url.pathname).toBe('https://www.googletagmanager.com/gtag/js');
    expect([...url.searchParams]).toEqual([['id', id]]);
    expect(referrer).toBeNull();

    const commands = await page.evaluate(() => window.dataLayer.map(entry => Array.from(entry)));
    expect(commands).toEqual([
        ['js', expect.anything()],
        ['config', id, {
            cookie_domain: 'none',
            cookie_expires: 15552000,
            cookie_update: false,
            page_location: origin + path,
            page_title: title,
            page_referrer: origin + '/',
            ignore_referrer: true,
            send_page_view: false,
            allow_google_signals: false,
            allow_ad_personalization_signals: false
        }],
        ['event', 'page_view', { send_to: id }]
    ]);
}
