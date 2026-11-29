const english = document.documentElement.lang === 'en';
const text = (da, en) => english ? en : da;

const printButton = document.querySelector('[data-print]');
if (printButton) {
    printButton.hidden = false;
    printButton.addEventListener('click', () => window.print());
}

const calendarHeader = document.querySelector('.calendar-header');
if (calendarHeader) {
    const calendar = calendarHeader.parentElement;
    const selectionId = 'calendar-selection';
    const fields = document.querySelector('.place-search').elements;
    const language = document.querySelector('[data-language-switch]');

    function setCalendarNavigation(month, week, anchor) {
        const switchUrl = new URL(language.href);
        const target = new URL(switchUrl.searchParams.get('returnUrl'), location.origin);
        for (const [name, value] of Object.entries({ month, week, anchor })) {
            const field = fields.namedItem(name);
            field.value = value;
            field.disabled = !value;
            if (name === 'anchor') {
                target.hash = value;
            } else if (value) {
                target.searchParams.set(name, value);
            } else {
                target.searchParams.delete(name);
            }
        }
        switchUrl.searchParams.set('returnUrl', target.pathname + target.search + target.hash);
        language.href = switchUrl.href;
    }

    function updateCalendarAnchor(hash = location.hash.slice(1)) {
        if (hash === 'month-title' || (hash === selectionId && fields.week.value)) {
            setCalendarNavigation(fields.month.value, fields.week.value, hash);
        } else if (hash === 'week-today' || hash === 'calendar-today') {
            const date = document.getElementById(hash)?.dataset.calendarDate;
            if (date) {
                setCalendarNavigation(date.slice(0, 7), date, selectionId);
            }
        }
    }

    updateCalendarAnchor();
    window.addEventListener('hashchange', () => updateCalendarAnchor());

    for (const link of document.querySelectorAll('[data-open-calendar-today]')) {
        link.addEventListener('click', () => {
            const anchor = link.hash.slice(1);
            const day = document.getElementById(anchor);
            if (day) {
                day.open = true;
                updateCalendarAnchor(anchor);
            } else if (link.getAttribute('href') === '#week-today') {
                link.href = calendarHeader.querySelector('[data-open-calendar-today]').href;
            }
        });
    }

    const updateHeaderHeight = () => {
        calendar.style.setProperty('--calendar-header-height', `${calendarHeader.offsetHeight}px`);
    };

    calendar.querySelector('.month-days')?.addEventListener('click', event => {
        const day = event.target.closest('summary')?.parentElement;
        if (day) {
            requestAnimationFrame(() => {
                if (day.open) {
                    const date = day.dataset.calendarDate;
                    setCalendarNavigation(date.slice(0, 7), date, selectionId);
                    day.scrollIntoView({ block: 'start' });
                }
            });
        }
    });

    if (location.hash === `#${selectionId}`) {
        const date = new URLSearchParams(location.search).get('week');
        const day = Array.from(calendar.querySelectorAll('[data-calendar-date]')).find(row =>
            row.dataset.calendarDate === date && row.getClientRects().length);
        if (day) {
            const summary = day.querySelector('summary');
            const anchor = summary ?? day.querySelector('th');
            // Point native fragment scrolling at the same day in either layout.
            document.getElementById(selectionId)?.removeAttribute('id');
            anchor.id = selectionId;
            window.addEventListener('pageshow', event => {
                if (!event.persisted) {
                    (summary ?? day).focus({ preventScroll: true });
                    anchor.scrollIntoView({ block: 'start' });
                }
            });
        }
    }

    const picker = calendar.querySelector('#calendar-date-picker');
    if (typeof picker.showModal === 'function') {
        const trigger = calendar.querySelector('.calendar-date-trigger');
        const form = picker.querySelector('form');
        const { month, year, day } = form.elements;
        const monthParameter = () => `${String(year.valueAsNumber).padStart(4, '0')}-${month.value.padStart(2, '0')}`;
        const updateDays = () => {
            const lastDay = new Date(0);
            lastDay.setUTCFullYear(year.valueAsNumber, Number(month.value), 0);
            const dayCount = lastDay.getUTCDate();
            for (const option of day.options) {
                option.hidden = option.disabled = Number(option.value) > dayCount;
            }
            if (Number(day.value) > dayCount) {
                day.value = dayCount;
            }
            month.setCustomValidity(monthParameter() >= picker.dataset.monthLimit ? text("Vælg en tidligere måned.", "Choose an earlier month.") : '');
        };

        trigger.hidden = false;
        calendar.querySelector('.calendar-month-text').hidden = true;
        trigger.addEventListener('click', () => {
            form.reset();
            updateDays();
            picker.showModal();
        });
        month.addEventListener('change', updateDays);
        year.addEventListener('input', updateDays);
        form.addEventListener('submit', event => {
            if (event.submitter?.formMethod === 'dialog') {
                return;
            }
            event.preventDefault();
            const url = new URL(form.action);
            const selectedMonth = monthParameter();
            url.searchParams.set('month', selectedMonth);
            url.searchParams.set('week', `${selectedMonth}-${day.value.padStart(2, '0')}`);
            url.hash = selectionId;
            location.assign(url.href);
        });
    }

    updateHeaderHeight();
    if ('ResizeObserver' in window) {
        new ResizeObserver(updateHeaderHeight).observe(calendarHeader);
    }
}

let timetable = document.querySelector('[data-refresh-url]');
if (timetable) {
    const announcement = document.querySelector('[data-prayer-announcement]');
    const refreshError = document.querySelector('[data-prayer-refresh-error]');
    const refreshMessage = refreshError.querySelector('[data-prayer-refresh-message]');
    const retry = refreshError.querySelector('[data-prayer-retry]');
    const correctionLink = document.querySelector('[data-correction-link]');
    const countdownPreference = 'salahtimes-hide-countdown';
    let countdownHidden = false;
    try {
        countdownHidden = localStorage.getItem(countdownPreference) === 'true';
    } catch {
        // The countdown can still be hidden when storage is unavailable.
    }
    let localDate;
    try {
        localDate = new Intl.DateTimeFormat('sv-SE', {
            timeZone: timetable.dataset.timeZone ?? 'Europe/Copenhagen', dateStyle: 'short'
        });
    } catch (error) {
        if (!(error instanceof RangeError)) {
            throw error;
        }
    }
    let timer;
    let midnightTimer;
    let countdownTimer;
    let currentTimer;
    let calendarDate = timetable.dataset.today;
    let updating = false;
    let serverTimeAtAnchor = Date.parse(timetable.dataset.renderedAt);
    let anchorAt = performance.now();

    function timetableNow(at = performance.now()) {
        return serverTimeAtAnchor + (at - anchorAt);
    }

    function scheduleRefresh(delay) {
        clearTimeout(timer);
        timer = window.setTimeout(refreshTimetable, Math.ceil(delay));
    }

    function scheduleFromTimetable() {
        const now = timetableNow();
        const delay = Date.parse(timetable.dataset.refreshAt) - now;
        scheduleRefresh(Number.isFinite(delay) ? Math.max(1000, delay + 1000) : 60000);

        clearTimeout(midnightTimer);
        const untilMidnight = Date.parse(timetable.dataset.midnight) - now;
        if (untilMidnight > 0) {
            midnightTimer = window.setTimeout(refreshTimetable, Math.ceil(untilMidnight));
        }
    }

    function updateCalendar(date) {
        for (const day of document.querySelectorAll('[data-calendar-date]')) {
            const today = day.dataset.calendarDate === date;
            day.classList.toggle('current-day', today);
            day.querySelector('[data-today-label]').hidden = !today;
            if (today) {
                day.id = day.dataset.todayAnchor;
            } else {
                day.removeAttribute('id');
            }
        }
    }

    function updateCountdown(card) {
        clearTimeout(countdownTimer);
        const countdown = card.querySelector('[data-prayer-countdown]');
        if (!countdown || card.hidden || document.hidden) {
            return;
        }

        const remaining = Date.parse(card.querySelector('time')?.dateTime) - timetableNow();
        const hasTime = Number.isFinite(remaining);
        const toggle = card.querySelector('[data-countdown-toggle]');
        if (toggle) {
            toggle.hidden = !hasTime;
            const label = countdownHidden
                ? text("Vis nedtælling", "Show countdown")
                : text("Skjul nedtælling", "Hide countdown");
            if (toggle.textContent !== label) {
                toggle.textContent = label;
            }
        }
        countdown.hidden = !hasTime || countdownHidden;
        if (countdown.hidden) {
            return;
        }

        if (remaining <= 0) {
            countdown.textContent = text("Tiden er inde", "It’s time");
            return;
        }

        const seconds = Math.ceil(remaining / 1000);
        const hours = Math.floor(seconds / 3600);
        const minutes = Math.floor(seconds / 60) % 60;
        const duration = [hours && `${hours} ${text("t.", "hr")}`,
            (hours || minutes) && `${minutes} ${text("min.", "min")}`, `${seconds % 60} ${text("sek.", "sec")}`];
        countdown.textContent = `${text('Om', 'In')} ${duration.filter(Boolean).join(' ')}`;
        countdownTimer = window.setTimeout(() => updateCountdown(card), remaining % 1000 || 1000);
    }

    function updateCurrentTile(stale, today) {
        clearTimeout(currentTimer);
        const tile = timetable.querySelector('[data-prayer-stage="current"]');
        if (!tile) {
            return;
        }

        const label = tile.querySelector('[data-live-stage]');
        const overnightEnd = Date.parse(timetable.dataset.overnightUntil);
        const knownOvernight = Number.isFinite(overnightEnd);
        const end = knownOvernight ? overnightEnd : Date.parse(timetable.dataset.refreshAt);
        const remaining = end - timetableNow();
        function endCurrent() {
            tile.removeAttribute('data-prayer-stage');
            label.hidden = true;
        }
        if (remaining <= 0 || (stale && !knownOvernight)) {
            endCurrent();
            return;
        }
        const status = timetable.dataset.currentDate < today ? text('Nu · I går', 'Now · Yesterday') : text('Nu', 'Now');
        if (label.textContent !== status) {
            label.textContent = status;
        }
        if (remaining > 0) {
            // Keep a known Isha interval on its tile through midnight, even if refresh fails.
            currentTimer = window.setTimeout(endCurrent, Math.ceil(remaining));
        }
    }

    function updateDisplayedDate() {
        const now = timetableNow();
        const today = localDate && Number.isFinite(now) ? localDate.format(now) : timetable.dataset.today;
        const hasTimes = Boolean(timetable.querySelector('.prayer-list'));
        const historical = timetable.dataset.today < today;
        const stale = historical || !refreshError.hidden;
        timetable.hidden = historical && !hasTimes;
        timetable.toggleAttribute('data-stale', stale);
        updateCurrentTile(stale, today);
        timetable.querySelector('[data-historical-times]').hidden = !historical;
        const card = timetable.querySelector('[data-next-prayer]');
        card.hidden = historical || (!refreshError.hidden && hasTimes);
        updateCountdown(card);
        timetable.setAttribute('aria-label', historical ? text("Historiske bønnetider", "Historical prayer times") : text("Dagens bønnetider", "Today’s prayer times"));
        if (calendarDate !== today) {
            updateCalendar(today);
            calendarDate = today;
        }

        if (!refreshError.hidden) {
            const message = historical || !hasTimes
                ? text("Dagens bønnetider kunne ikke hentes.", "Today’s prayer times could not be loaded.")
                : text("Tiderne kunne ikke opdateres. Du ser de senest hentede tider for i dag.", "The times could not be refreshed. Showing the last available times for today.");
            if (refreshMessage.textContent !== message) {
                refreshMessage.textContent = message;
            }
        }
    }

    async function refreshTimetable() {
        updateDisplayedDate();
        if (updating || document.hidden) {
            return;
        }
        // Keep a focused method link intact until the reader moves away.
        if (timetable.contains(document.activeElement) && document.activeElement.matches('a')) {
            scheduleRefresh(1000);
            return;
        }

        updating = true;
        retry.setAttribute('aria-busy', 'true');
        const request = new AbortController();
        const deadline = setTimeout(() => request.abort(), 10000);
        try {
            const response = await fetch(timetable.dataset.refreshUrl, { signal: request.signal });
            const incomingReceivedAt = performance.now();
            if (!response.ok) {
                throw new Error('Timetable unavailable');
            }
            const html = new DOMParser().parseFromString(await response.text(), 'text/html');
            const incoming = html.querySelector('[data-refresh-url]');
            const incomingRenderedAt = Date.parse(incoming?.dataset.renderedAt);
            // A slow response must not wind the clock back to the instant it was rendered.
            const previousEstimate = timetableNow(incomingReceivedAt);
            const incomingAnchor = Number.isFinite(previousEstimate) ? Math.max(previousEstimate, incomingRenderedAt) : incomingRenderedAt;
            const incomingNow = incomingAnchor + (performance.now() - incomingReceivedAt);
            if (incoming?.dataset.currentPlace !== timetable.dataset.currentPlace ||
                incoming.dataset.asrMethod !== timetable.dataset.asrMethod || incoming.dataset.angles !== timetable.dataset.angles ||
                incoming.dataset.timeZone !== timetable.dataset.timeZone || !Number.isFinite(incomingRenderedAt) ||
                (localDate && (incoming.dataset.today !== localDate.format(incomingRenderedAt) ||
                    incoming.dataset.today !== localDate.format(incomingNow))) || !incoming.querySelector('.prayer-list')) {
                throw new Error('Timetable unavailable');
            }
            if (timetable.contains(document.activeElement) && document.activeElement.matches('a')) {
                scheduleRefresh(1000);
                return;
            }
            const previousNext = timetable.querySelector('[data-next-prayer]');
            const next = incoming.querySelector('[data-next-prayer]');
            const nextLabel = next.querySelector('[data-next-prayer-label]').textContent.trim();
            const nextTime = next.querySelector('time');
            if (nextLabel !== previousNext.querySelector('[data-next-prayer-label]').textContent.trim() ||
                nextTime?.dateTime !== previousNext.querySelector('time')?.dateTime) {
                next.classList.add('prayer-updated');
                announcement.textContent = `${next.querySelector('h2').textContent} ${nextLabel}`.replace(/\s+/g, ' ');
            }
            if (correctionLink && incoming.dataset.correctionUrl) {
                correctionLink.href = incoming.dataset.correctionUrl;
            }

            const countdownFocused = document.activeElement.matches('[data-countdown-toggle]');
            timetable.replaceWith(incoming);
            timetable = incoming;
            serverTimeAtAnchor = incomingAnchor;
            anchorAt = incomingReceivedAt;
            if (document.activeElement === retry) {
                next.querySelector('h2').focus();
            }
            refreshError.hidden = true;
            updateDisplayedDate();
            if (countdownFocused) {
                const toggle = next.querySelector('[data-countdown-toggle]:not([hidden])');
                (toggle ?? next.querySelector('h2')).focus({ preventScroll: true });
            }
            scheduleFromTimetable();
        } catch {
            refreshError.hidden = false;
            updateDisplayedDate();
            scheduleRefresh(60000);
        } finally {
            clearTimeout(deadline);
            retry.removeAttribute('aria-busy');
            updating = false;
        }
    }

    timetable.parentElement.addEventListener('click', event => {
        const toggle = event.target.closest('[data-countdown-toggle]');
        if (!toggle) {
            return;
        }
        countdownHidden = !countdownHidden;
        try {
            localStorage.setItem(countdownPreference, String(countdownHidden));
        } catch {
            // The current page still honors the preference.
        }
        updateCountdown(toggle.closest('[data-next-prayer]'));
    });
    retry.addEventListener('click', event => {
        event.preventDefault();
        refreshTimetable();
    });
    document.addEventListener('visibilitychange', refreshTimetable);
    window.addEventListener('pageshow', event => {
        if (event.persisted) {
            refreshTimetable();
        }
    });
    window.addEventListener('online', () => {
        if (!refreshError.hidden) {
            refreshTimetable();
        }
    });
    updateDisplayedDate();
    scheduleFromTimetable();
}

const offline = document.querySelector('[data-offline-controls]');
if (offline && 'serviceWorker' in navigator && 'caches' in window) {
    const save = offline.querySelector('[data-save-offline]');
    const open = offline.querySelector('[data-open-offline]');
    const status = offline.querySelector('[data-offline-status]');
    const cacheName = 'salahtimes-offline-plan';
    const worker = new URL(offline.dataset.worker, location.href);
    offline.hidden = false;

    caches.match(open.href, { cacheName }).then(plan => { open.hidden = !plan; }).catch(() => {});
    save.addEventListener('click', async () => {
        save.disabled = true;
        status.textContent = text("Gemmer bønneplanen…", "Saving the timetable…");
        try {
            const response = await fetch(offline.dataset.offlinePlan);
            if (!response.ok || response.redirected) {
                throw new Error('Offline plan unavailable');
            }
            await navigator.serviceWorker.register(worker);
            await navigator.serviceWorker.ready;
            const cache = await caches.open(cacheName);
            await cache.addAll(['css/site.css', 'icons/crescent.svg', 'icons/favicon.svg'].map(path => new URL(path, worker).href));
            await cache.put(open.href, response);
            open.hidden = false;
            status.textContent = text("Bønneplanen er gemt i denne browser.", "The timetable has been saved in this browser.");
        } catch {
            status.textContent = text("Bønneplanen kunne ikke gemmes. Prøv igen, når du er online.", "The timetable could not be saved. Try again when you’re online.");
        } finally {
            save.disabled = false;
        }
    });
}
