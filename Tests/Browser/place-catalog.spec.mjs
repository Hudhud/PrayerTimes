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

test('a warm browser finds a routable place after a catalog release replaces its slug', async ({ page, context, browserName }) => {
    test.skip(browserName !== 'chromium' || test.info().project.name !== 'desktop', 'Uses one real HTTP cache across two web hosts.');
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
        const previous = await picker.getAttribute('data-world-catalog');
        await expect(picker).toHaveAttribute('data-world-catalog', /\?v=/);
        const snapshot = await page.request.get(new URL(previous, origin).href);
        const unchanged = await page.request.get(new URL(previous, origin).href, {
            headers: { 'if-none-match': snapshot.headers().etag }
        });
        expect(unchanged.status()).toBe(304);

        await page.goto('about:blank');
        await server.stop();
        server = await startRelease(join(temp, 'b'), origin);

        await select(origin, newSlug);
        expect(await picker.getAttribute('data-world-catalog')).not.toBe(previous);
        expect((await page.request.get(`${origin}/${oldSlug}`)).status()).toBe(404);
        for (const anchor of ['koebenhavn', 'odense', 'aarhus', 'aalborg', 'post-8000']) {
            expect((await page.request.get(`${origin}/${anchor}`)).ok()).toBeTruthy();
        }
    } finally {
        await server?.stop();
        await rm(temp, { recursive: true, force: true });
    }
});
