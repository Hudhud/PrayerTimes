import { expect, test } from '@playwright/test';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { cp, mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const web = fileURLToPath(new URL('../../Web/', import.meta.url));

async function writeRelease(root, place) {
    await mkdir(join(root, 'data'), { recursive: true });
    await cp(join(web, 'wwwroot', 'js'), join(root, 'js'), { recursive: true });
    await cp(join(web, 'wwwroot', 'data', 'prayer-places.json'), join(root, 'data', 'prayer-places.json'));
    await writeFile(join(root, 'data', 'prayer-cities-world.json'), JSON.stringify([place]));
}

async function startRelease(root, origin = 'http://127.0.0.1:0') {
    const child = spawn(process.env.TEST_DOTNET ?? 'dotnet', [
        'bin/Release/net10.0/Web.dll', '--urls', origin, '--webroot', root
    ], {
        cwd: web,
        env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Production', Serilog__LogFilePath: join(root, '../web.log') }
    });
    const exited = once(child, 'exit');
    const stop = async () => {
        if (child.exitCode === null) {
            child.kill();
        }
        await exited;
    };
    const listening = new Promise(resolve => {
        let output = '';
        child.stdout.on('data', chunk => {
            output += chunk;
            const match = output.match(/Now listening on: (http:\/\/127\.0\.0\.1:\d+)/);
            if (match) {
                resolve(match[1]);
            }
        });
    });
    const deadline = AbortSignal.timeout(10000);
    try {
        const url = await Promise.race([
            listening,
            exited.then(([code]) => { throw new Error(`Release server exited with code ${code}`); }),
            once(deadline, 'abort').then(() => { throw new Error('Release server did not start'); })
        ]);
        return { url, stop };
    } catch (error) {
        await stop();
        throw error;
    }
}

test('a warm browser finds a routable place after a catalog release replaces its slug', async ({ page, context }, testInfo) => {
    test.skip(testInfo.project.name !== 'desktop', 'Uses one real HTTP cache across two web hosts.');
    const temp = await mkdtemp(join(tmpdir(), 'salah-catalog-'));
    let server;
    const coordinates = { latitude: 0, longitude: -140 };
    const place = { ...coordinates, name: 'Release A', area: 'Test', timeZoneId: 'Pacific/Tahiti', countryCode: 'PF' };
    const oldSlug = 'city-9012345671';
    const newSlug = 'city-9012345672';
    const select = async (origin, slug) => {
        await page.goto(origin);
        const button = page.getByRole('button', { name: 'Brug min placering', exact: true });
        await button.click();
        await expect(page).toHaveURL(`${origin}/${slug}`);
        await expect(page.getByRole('heading', { level: 1 })).toContainText(slug === oldSlug ? 'Release A' : 'Release B');
    };

    try {
        await writeRelease(join(temp, 'a'), { ...place, id: oldSlug });
        await writeRelease(join(temp, 'b'), { ...place, id: newSlug, name: 'Release B' });
        server = await startRelease(join(temp, 'a'));
        const origin = server.url;
        await context.grantPermissions(['geolocation'], { origin });
        await context.setGeolocation({ ...coordinates, accuracy: 20 });

        await select(origin, oldSlug);
        const picker = page.locator('[data-use-location]');
        const nearby = new URL(await picker.getAttribute('data-nearby-catalog'), origin).href;
        const snapshot = await page.request.get(nearby);
        expect(snapshot.headers()['cache-control']).toBe('public, no-cache');
        const unchanged = await page.request.get(nearby, {
            headers: { 'if-none-match': snapshot.headers().etag }
        });
        expect(unchanged.status()).toBe(304);
        expect(unchanged.headers().vary).toBe('Accept-Encoding');

        await page.goto('about:blank');
        await server.stop();
        server = await startRelease(join(temp, 'b'), origin);

        await select(origin, newSlug);
        const changed = await page.request.get(nearby, {
            headers: { 'if-none-match': snapshot.headers().etag }
        });
        expect(changed.status()).toBe(200);
        expect(changed.headers().etag).not.toBe(snapshot.headers().etag);
        expect((await page.request.get(`${origin}/${oldSlug}`)).status()).toBe(404);
        for (const anchor of ['koebenhavn', 'odense', 'aarhus', 'aalborg', 'post-8000']) {
            expect((await page.request.get(`${origin}/${anchor}`)).ok()).toBeTruthy();
        }
    } finally {
        await server?.stop();
        await rm(temp, { recursive: true, force: true });
    }
});

test('the compact location catalog preserves coordinates, names and search order for every named place', async ({ request }, testInfo) => {
    test.skip(testInfo.project.name !== 'desktop', 'Compares the full snapshots once.');
    const [compact, local, world] = await Promise.all(
        ['nearby-places-v1.json', 'prayer-places.json', 'prayer-cities-world.json'].map(filename =>
            request.get(`/data/${filename}`, { headers: { 'accept-encoding': 'gzip' } })));
    expect(compact.ok()).toBeTruthy();
    expect(compact.headers()['content-encoding']).toBe('gzip');
    const original = await Promise.all([local.json(), world.json()]);
    const expected = original.map(places => places.filter(place => !place.postalCode)
        .map(({ id, name, latitude, longitude }) => [id, name, latitude, longitude]));
    expect(await compact.json()).toEqual(expected);
    const decodedBytes = (await compact.body()).length;
    expect(decodedBytes).toBeLessThan(((await local.body()).length + (await world.body()).length) / 3);
});

for (const [location, latitude, longitude, slug] of [
    ['Aarhus', 56.162939, 10.203921, 'aarhus'],
    ['the Danish side of the border', 54.841, 9.408, 'sted-2618148'],
    ['the German side of the border', 54.803, 9.419, 'city-2926271'],
    ['Tokyo', 35.6895, 139.69171, 'city-1850147'],
    ['London, Ontario', 42.98339, -81.23304, 'city-6058560']
]) {
    test(`compact lookup opens the same place near ${location}`, async ({ page }) => {
        await mockLocation(page, latitude, longitude);
        await page.goto('/');
        const requests = [];
        page.on('request', request => {
            if (request.resourceType() === 'fetch') {
                const url = new URL(request.url());
                requests.push({ path: url.pathname, query: url.search, data: request.postData() });
            }
        });
        await page.locator('[data-location-shortcut]').click();
        await expect(page).toHaveURL(new RegExp(`/${slug}$`));
        expect(requests).toEqual([{ path: '/data/nearby-places-v1.json', query: '', data: null }]);
    });
}

test('a failed location download allows search and a successful retry', async ({ page }) => {
    await mockLocation(page, 56.162939, 10.203921);
    await page.route('**/data/nearby-places-v1.json', route => route.abort('failed'), { times: 1 });
    await page.goto('/');
    await page.locator('[data-location-shortcut]').click();

    const status = page.getByRole('status').filter({ hasText: 'Placeringen kunne ikke bruges.' });
    await expect(status).toBeVisible();
    const search = page.getByRole('combobox', { name: 'By eller postnummer' });
    await search.fill('8000');
    await expect(page.getByRole('option', { name: /8000 Aarhus C/ })).toBeVisible();

    await page.locator('[data-use-location]').click();
    await expect(page).toHaveURL(/\/aarhus$/);
});

test('typing a search cancels a pending location download without navigating', async ({ page }) => {
    await mockLocation(page, 56.162939, 10.203921);
    let release;
    const held = new Promise(resolve => { release = resolve; });
    await page.route('**/data/nearby-places-v1.json', async route => {
        await held;
        await route.continue();
    }, { times: 1 });
    await page.goto('/');
    const requested = page.waitForRequest('**/data/nearby-places-v1.json');
    await page.locator('[data-location-shortcut]').click();
    try {
        await requested;
        await expect(page.getByText('Finder et sted i nærheden…')).toBeVisible();
        await page.getByRole('combobox', { name: 'By eller postnummer' }).fill('8000');
        await expect(page.getByText('Finder et sted i nærheden…')).toBeHidden();
        await expect(page.getByRole('option', { name: /8000 Aarhus C/ })).toBeVisible();
    } finally {
        release();
    }
    await expect(page).toHaveURL(/\/$/);
});

async function mockLocation(page, latitude, longitude) {
    await page.addInitScript(coords => {
        Object.defineProperty(navigator, 'geolocation', {
            value: { getCurrentPosition: success => success({ coords }) }
        });
    }, { latitude, longitude, accuracy: 20 });
}
