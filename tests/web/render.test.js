'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { loadPageDom, renderedList, settled } = require('./load-page.js');
const { fixture } = require('./fixtures.js');
const { HOUR, DAY, ago } = require('./fixed-clock.js');
const { rowOf, coverBox, imgAttribute, decoded } = require('./cover-markup.js');

// `render` is the one function that consumes a server response, and until now the one function with
// no test. These capture what it already does, against a response of the shape the server really
// produces. They are characterization tests: they pass against untouched code, and their value is
// that they fail when the page and the server stop agreeing.
//
// They assert on the string the page wrote. Nothing here parses markup; see
// specs/005-page-json-casing/contracts/page-sandbox.md for what that does and does not prove.

const WAITING = 'No data yet. New Releases is waiting for its first refresh.';

test('with stored releases the panel holds one row per item', () => {
    const body = fixture('releases.json');

    const { panel } = renderedList(body);

    assert.equal(panel.match(/class="nr-row"/g).length, body.items.length);
});

test('with stored releases the panel does not hold the waiting message', () => {
    assert.doesNotMatch(renderedList(fixture('releases.json')).panel, new RegExp(WAITING));
});

test('with no stored releases the panel holds the waiting message', () => {
    assert.match(renderedList(fixture('releases-empty.json')).panel, new RegExp(WAITING));
});

test('with no stored releases the panel holds no row', () => {
    assert.doesNotMatch(renderedList(fixture('releases-empty.json')).panel, /class="nr-row"/);
});

test('with stored releases but nothing in this selection the panel says so', () => {
    const body = { ...fixture('releases.json'), items: [] };

    assert.match(renderedList(body).panel, /Nothing missing for this selection\./);
});

test('a rendered row carries its artist, title, type, date and state', () => {
    const { panel } = renderedList(fixture('releases.json'));

    assert.match(panel, /Closer to Grey/);
    assert.match(panel, /Chromatics/);
    assert.match(panel, /<span class="nr-badge">Album<\/span>/);
    assert.match(panel, /<span>2019-10-02<\/span>/);
    assert.match(panel, /nr-badge-state" role="status">Missing</);
});

test('an Incomplete row carries its missing tracks and the edition they were compared with', () => {
    const { panel } = renderedList(fixture('releases.json'));

    assert.match(panel, /2 missing tracks/);
    assert.match(panel, /<li>Into the Black<\/li>/);
    assert.match(panel, /compared with Kill for Love \(deluxe edition\) from musicbrainz/);
});

test('a rendered row carries one link per Listen link and one small MusicBrainz link', () => {
    const body = fixture('releases.json');

    const { panel } = renderedList(body);

    const links = body.items.reduce((total, item) => total + item.listen.length + (item.sources.some(s => s.source === 'musicbrainz') ? 1 : 0), 0);
    assert.equal(panel.match(/ target="_blank"/g).length, links);
});

test('an undated row is grouped and printed as Undated', () => {
    const { panel } = renderedList(fixture('releases.json'));

    assert.match(panel, /<h2>Undated<\/h2>/);
    assert.match(panel, /<span>Undated<\/span>/);
});

test('on the Archive tab a row carries its archived badge and the kind of the decision', () => {
    const { panel } = renderedList(fixture('releases.json'), { archive: true });

    assert.match(panel, /<span class="nr-badge">Have it, In library<\/span>/);
});

test('with no instant on record the staleness line is empty and the list still renders', () => {
    const body = { ...fixture('releases.json'), releasesLastCheckedAt: null };

    const { panel, staleness } = renderedList(body);

    assert.equal(staleness.textContent, '');
    assert.equal(staleness.hidden, true);
    assert.match(panel, /class="nr-row"/);
});

test('with an instant older than the refresh interval the staleness sentence appears', () => {
    const { staleness } = renderedList(fixture('releases-stale.json'));

    assert.equal(staleness.textContent, 'Releases last checked 7 weeks ago.');
    assert.equal(staleness.hidden, false);
});

// 002 FR-006: the page hands the rule the interval the response carries, not a fixed day. Every
// fixture serves 24, so these two set it on either side.
test('a weekly interval keeps a two-day-old instant quiet', () => {
    const { staleness } = renderedList({ ...fixture('releases.json'), releasesLastCheckedAt: ago(2 * DAY), refreshIntervalHours: 168 });

    assert.equal(staleness.textContent, '');
    assert.equal(staleness.hidden, true);
});

test('a six-hour interval states a twelve-hour-old instant', () => {
    const { staleness } = renderedList({ ...fixture('releases.json'), releasesLastCheckedAt: ago(12 * HOUR), refreshIntervalHours: 6 });

    assert.equal(staleness.textContent, 'Releases last checked 12 hours ago.');
    assert.equal(staleness.hidden, false);
});

// The click handler reads a row's `data-action` and joins it into the path it posts. This pins the
// half in the markup: the values are the action segments the plugin registers. The join itself is
// pinned by U72 in requests.test.js, one test per action, since the stand-in models `closest` (007 cycle 72).
test('a rendered row offers the actions under the names the decision routes are served under', () => {
    const { panel } = renderedList(fixture('releases.json'));
    const archived = renderedList(fixture('releases.json'), { archive: true }).panel;
    const wanted = renderedList(fixture('releases.json'), { wanted: true }).panel;
    const actions = html => [...new Set([...html.matchAll(/data-action="(\w+)"/g)].map(m => m[1]))];

    // 010 FR-002b: the buttons of each view, in order, and no others.
    assert.deepEqual(actions(panel), ['WantIt', 'Ignore', 'HaveIt']);
    assert.deepEqual(actions(wanted), ['HaveIt', 'Ignore', 'Restore']);
    assert.deepEqual(actions(archived), ['Restore', 'WantIt']);
});

test('a narrowed response lists only what it carries', () => {
    const body = fixture('releases-filtered.json');

    const { panel } = renderedList(body);

    assert.equal(panel.match(/class="nr-row"/g).length, 1);
    assert.equal(body.items.length, 1);
    assert.doesNotMatch(panel, /Kill for Love/);
});

// 002 A9 / SC-008: a title arrives from MusicBrainz or Deezer and is concatenated into the row's
// markup. `esc.test.js` pins the helper; these pin that the row actually uses it.
const MARKUP_TITLE = '<img src=x onerror=alert(1)>';

function renderedWithTitle(title) {
    const body = fixture('releases.json');
    return renderedList({ ...body, items: [{ ...body.items[0], title }] }).panel;
}

test('a title containing markup is written into the row as text', () => {
    assert.match(renderedWithTitle(MARKUP_TITLE), /<div class="nr-title">&lt;img src=x onerror=alert\(1\)&gt;<\/div>/);
});

test('a title containing markup appears nowhere in the row unescaped', () => {
    assert.equal(renderedWithTitle(MARKUP_TITLE).indexOf(MARKUP_TITLE), -1);
});

// The title is also written into three attributes (`data-title` and both buttons' `aria-label`),
// where a quote, not markup, is what breaks out. Four places, each escaped in full.
const QUOTED_TITLE = `"'><img src=x onerror=alert(1)>`;

test('a title containing quotes is escaped in every place the row writes it', () => {
    // Five places, and one more for each Listen link of the row, whose aria-label names the title (013).
    assert.equal((renderedWithTitle(QUOTED_TITLE).match(/&quot;&#39;&gt;&lt;img src=x onerror=alert\(1\)&gt;/g) ?? []).length, 5 + fixture('releases.json').items[0].listen.length);
});

// 007 US2: the cover box each row opens with. The markup is read as a string; what a browser does
// with a failing image is in cover-fallback.test.js.

const BOTH_SOURCES = 101; // releases.json: Closer to Grey, at MusicBrainz and Deezer

test('U48: a row\'s cover image src is its first cover URL', () => {
    const body = fixture('releases.json');

    const box = coverBox(renderedList(body).panel, BOTH_SOURCES);

    assert.equal(imgAttribute(box, 'src'), body.items.find(i => i.id === BOTH_SOURCES).covers[0]);
});

test('U49: a row\'s cover image lists the remaining cover URLs, in order, as its fallbacks', () => {
    const body = fixture('releases.json');

    const box = coverBox(renderedList(body).panel, BOTH_SOURCES);

    assert.equal(imgAttribute(box, 'data-fallback'), body.items.find(i => i.id === BOTH_SOURCES).covers.slice(1).join(' '));
});

test('U50: a row\'s cover image loads lazily', () => {
    assert.equal(imgAttribute(coverBox(renderedList(fixture('releases.json')).panel, BOTH_SOURCES), 'loading'), 'lazy');
});

test('U51: a row\'s cover image sends no referrer', () => {
    assert.equal(imgAttribute(coverBox(renderedList(fixture('releases.json')).panel, BOTH_SOURCES), 'referrerpolicy'), 'no-referrer');
});

test('U52: a row\'s cover image declares a 64 by 64 box', () => {
    const box = coverBox(renderedList(fixture('releases.json')).panel, BOTH_SOURCES);

    assert.deepEqual([imgAttribute(box, 'width'), imgAttribute(box, 'height')], ['64', '64']);
});

test('U53: a row with no cover URL writes the cover box with no image', () => {
    const body = fixture('releases.json');
    body.items.find(i => i.id === BOTH_SOURCES).covers = [];

    assert.equal(coverBox(renderedList(body).panel, BOTH_SOURCES), '');
});

test('U54: cover URLs are written escaped, in the src and in the fallbacks', () => {
    const body = fixture('releases.json');
    body.items.find(i => i.id === BOTH_SOURCES).covers = ['https://x.test/a"><script>', 'https://x.test/b?c=1&d=2'];

    const box = coverBox(renderedList(body).panel, BOTH_SOURCES);

    assert.deepEqual([imgAttribute(box, 'src'), imgAttribute(box, 'data-fallback')], ['https://x.test/a&quot;&gt;&lt;script&gt;', 'https://x.test/b?c=1&amp;d=2']);
});

test('A10: a rendered cover image has empty alt text, so a screen reader skips it', () => {
    assert.equal(imgAttribute(coverBox(renderedList(fixture('releases.json')).panel, BOTH_SOURCES), 'alt'), '');
});

test('A12: an Archive-tab row writes Restore inside .nr-actions, under the same rule as Ignore and Have it', () => {
    const { panel } = renderedList(fixture('releases.json'), { archive: true });

    assert.match(panel, /<div class="nr-actions"><button type="button" data-action="Restore"/);
});

/** Where each link of the row with `id` points, as a browser reads it, in order. */
const sourceLinks = (panel, id) => [...rowOf(panel, id).matchAll(/<a href="([^"]*)"[^>]*target="_blank"/g)].map(([, href]) => decoded(href));

/** The addresses a row is expected to link to: its Listen links in order, then its MusicBrainz source when it has one (spec 013). */
const expectedLinks = item => [...item.listen.map(l => l.url), ...item.sources.filter(s => s.source === 'musicbrainz').map(s => s.url)];

// U70, characterization (maintainer decision T083), updated by 013: the links point at their address, in order.
test('U70: each link of a row points at its address, Listen links first and the MusicBrainz link last', () => {
    const body = fixture('releases.json');
    const { panel } = renderedList(body);
    const hrefs = item => sourceLinks(panel, item.id);

    assert.deepEqual(body.items.map(hrefs), body.items.map(expectedLinks));
});

// 007 T091 group A, characterization (BASELINE), updated by 013.
test('U77: a release with four Listen links shows four Listen links in order, then the MusicBrainz link', () => {
    const body = fixture('releases.json');
    const four = { ...body.items[0], listen: [...body.items[0].listen, { service: 'YouTube', url: 'https://www.youtube.com/watch?v=199' }] };
    const { panel } = renderedList({ ...body, items: [four] });

    assert.deepEqual(sourceLinks(panel, four.id), expectedLinks(four));
});

// 007 T091 group B, characterization (BASELINE): the page shows the right words. Only the sentences no
// earlier test reads are pinned here.

test('U78: a list that fails to load says it could not load', async () => {
    const { document } = loadPageDom('user-view.html', { ApiClient: { ajax: () => Promise.reject(new Error('offline')) } });
    await settled();

    assert.equal(document.getElementById('nr-panel').innerHTML, '<p class="nr-empty">Could not load New Releases.</p>');
});

for (const [label, body] of [
    ['with stored releases', { ...fixture('releases.json'), items: [] }],
    ['before the first refresh', fixture('releases-empty.json')],
]) {
    test(`010: an empty Want it list says how a release gets there, ${label}`, () => {
        assert.equal(renderedList(body, { wanted: true }).panel, '<p class="nr-empty">Nothing on the Want it list. Choose Want it on a release to add it.</p>');
    });

    test(`U79: an empty Archive says the Archive is empty, ${label}`, () => {
        assert.equal(renderedList(body, { archive: true }).panel, '<p class="nr-empty">The Archive is empty.</p>');
    });
}

/** Each Release action button of the row with `id`, as `[screen-reader label, visible text]`. The artist button (011) is not one: it carries `data-artist-action`. */
const buttonsOf = (panel, id) => [...rowOf(panel, id).matchAll(/<button [^>]*\bdata-action="[^"]*" aria-label="([^"]*)">([^<]*)<\/button>/g)].map(([, label, text]) => [label, text]);

test('U80: the buttons read Want it, Ignore, Have it and Restore, and their screen-reader labels name the release', () => {
    const body = fixture('releases.json');

    assert.deepEqual([buttonsOf(renderedList(body).panel, 101), buttonsOf(renderedList(body, { wanted: true }).panel, 101), buttonsOf(renderedList(body, { archive: true }).panel, 104)], [
        [['Mark Closer to Grey as Want it', 'Want it'], ['Ignore Closer to Grey', 'Ignore'], ['Mark Closer to Grey as Have it', 'Have it']],
        [['Mark Closer to Grey as Have it', 'Have it'], ['Ignore Closer to Grey', 'Ignore'], ['Restore Closer to Grey', 'Restore']],
        [['Restore II', 'Restore'], ['Mark II as Want it', 'Want it']],
    ]);
});

test('U81: an Upcoming release\'s state badge reads "Upcoming, not yet released"', () => {
    const badge = /nr-badge-state" role="status">([^<]*)</.exec(rowOf(renderedList(fixture('releases.json')).panel, 103));

    assert.equal(badge?.[1], 'Upcoming, not yet released');
});

test('U81: in the Archive tab, an ignored release\'s badge reads "Ignored"', () => {
    const body = fixture('releases.json');
    const ignored = { ...body, items: [{ ...body.items[3], archived: { kind: 'Ignore', decidedAt: '2026-09-18T11:04:00+00:00' } }] };

    assert.equal(/<span class="nr-badge">(Ignored|Have it, In library)<\/span>/.exec(renderedList(ignored, { archive: true }).panel)?.[1], 'Ignored');
});


test('U82: one missing track is counted in the singular', () => {
    const body = fixture('releases.json');
    const one = { ...body, items: [{ ...body.items[1], missingTracks: ['Into the Black'] }] };

    assert.match(renderedList(one).panel, /<summary>1 missing track<\/summary>/);
});

test('U83: the links read the service names, then MusicBrainz', () => {
    assert.deepEqual([...rowOf(renderedList(fixture('releases.json')).panel, 101).matchAll(/target="_blank"[^>]*>([^<]*)<\/a>/g)].map(([, text]) => text), ['Bandcamp', 'Deezer', 'Spotify', 'MusicBrainz']);
});

// 007 T091 group C, characterization (BASELINE).
test('U88: every link opens in a new tab without access to the page', () => {
    const body = fixture('releases.json');
    const { panel } = renderedList(body);
    const links = [...panel.matchAll(/<a href="[^"]*"( [^>]*)>/g)].map(([, rest]) => rest).filter(rest => rest.includes('target'));

    assert.equal(links.length, body.items.flatMap(expectedLinks).length);
    assert.ok(links.every(rest => rest.includes(' target="_blank" rel="noopener"')));
});

// 013 US1: Listen links, named for their service, in the order the server sends.
const rowLinks = (panel, id) => [...rowOf(panel, id).matchAll(/<a href="([^"]*)"([^>]*)>([^<]*)<\/a>/g)].map(([, href, rest, text]) => ({ href: decoded(href), rest, text }))
    .filter(link => link.rest.includes('target'));

test('U90: a Listen link has its service as text, its address as href and an aria-label naming the title and the service', () => {
    const body = fixture('releases.json');
    const links = rowLinks(renderedList(body).panel, 101);

    assert.deepEqual(links.slice(0, 3).map(l => [l.text, l.href]), body.items[0].listen.map(l => [l.service, l.url]));
    assert.ok(links.slice(0, 3).every((l, i) => l.rest.includes(` aria-label="Listen to Closer to Grey on ${body.items[0].listen[i].service}"`)));
});

test('U91: a card with no Listen link writes no Listen link and no empty element for it', () => {
    const body = fixture('releases.json');
    const links = rowLinks(renderedList({ ...body, items: [{ ...body.items.find(i => i.id === 104), listen: [] }] }).panel, 104);

    assert.deepEqual(links.map(l => l.text), ['MusicBrainz']);
    assert.doesNotMatch(renderedList({ ...body, items: [{ ...body.items[3], listen: [] }] }).panel, /aria-label="Listen/);
});

// 013 US2: one row, Listen links first, one small MusicBrainz link, never a Deezer source link.
test('U92: a release at both sources writes the MusicBrainz link once, after the Listen links, with the small-link class', () => {
    const links = rowLinks(renderedList(fixture('releases.json')).panel, 101);
    const musicBrainz = links.filter(l => l.text === 'MusicBrainz');

    assert.equal(musicBrainz.length, 1);
    assert.equal(links.at(-1), musicBrainz[0]);
    assert.match(musicBrainz[0].rest, / class="nr-source"/);
    assert.ok(links.filter(l => l !== musicBrainz[0]).every(l => !l.rest.includes('nr-source')));
});

test('U93: a release that only Deezer lists writes its Deezer Listen link and no small source link', () => {
    const links = rowLinks(renderedList(fixture('releases.json')).panel, 103);

    assert.deepEqual(links.map(l => l.text), ['Deezer']);
    assert.doesNotMatch(links[0].rest, /nr-source/);
});

test('U94: no card writes a Deezer link that is not a Listen link', () => {
    const body = fixture('releases.json');
    const { panel } = renderedList(body);
    const deezerLinks = body.items.flatMap(item => rowLinks(panel, item.id).filter(l => l.text === 'Deezer'));

    assert.equal(deezerLinks.length, body.items.flatMap(item => item.listen.filter(l => l.service === 'Deezer')).length);
    assert.ok(deezerLinks.every(l => l.rest.includes('aria-label="Listen to ')));
});
