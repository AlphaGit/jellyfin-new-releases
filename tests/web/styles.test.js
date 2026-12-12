'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { pageSource } = require('./load-page.js');

// 007 US2–US4: the stylesheet rules the view's layout and contrast depend on. The fake DOM does no
// layout (specs/005-page-json-casing/contracts/page-sandbox.md), so these assert the declarations
// in the page's own `<style>` block. Pixels are checked in the real-browser pass, quickstart.md §2.

const PAGE = pageSource('user-view.html');
const STYLE = /<style>([\s\S]*?)<\/style>/.exec(PAGE)[1];
const SCOPE = '#nr-user-view ';

/** What the stylesheet readers match: an `@media` opening, a rule with its declarations, or a closing brace. */
const CSS_BLOCKS = /(@media[^{]*)\{|([^{}]+)\{([^{}]*)\}|\}/g;

/** Every rule block in `css`, in source order, as `{ media, selectors, body }`: `media` is the enclosing `@media` condition, or `''`. */
function blocks(css = STYLE) {
    const found = [];
    let media = '';
    for (const [, open, selectors, body] of css.matchAll(CSS_BLOCKS)) {
        if (open) media = open.trim();
        else if (selectors) found.push({ media, selectors: selectors.trim().replace(/\s+/g, ' '), body });
        else media = '';
    }
    return found;
}

/** Every rule in `css`, `@media` blocks included, once per selector in its list, with its `@media` condition. */
function rules(css = STYLE) {
    return blocks(css).flatMap(({ media, selectors, body }) => {
        const declared = {};
        for (const declaration of body.split(';')) {
            const at = declaration.indexOf(':');
            if (at > 0) declared[declaration.slice(0, at).trim()] = declaration.slice(at + 1).trim();
        }
        return selectors.split(',').map(selector => ({ selector: selector.trim(), media, declared }));
    });
}

/** Every `property: value` declared for `selector` by a rule under `media` (`''` for the top level) whose selector list names it. Later rules win, as in CSS. */
function declarations(selector, media = '') {
    return Object.assign({}, ...rules().filter(rule => rule.media === media && rule.selector === SCOPE + selector).map(rule => rule.declared));
}

/**
 * Every rule block in `css`, in source order, as `[selectors, declarations]`: the selector list with its
 * `@media` condition in front when it has one, and the declarations joined by `; `, whitespace collapsed.
 */
function stylesheet(css = STYLE) {
    return blocks(css).map(({ media, selectors, body }) =>
        [(media ? media + ' ' : '') + selectors, body.split(';').map(d => d.trim().replace(/\s+/g, ' ')).filter(Boolean).join('; ')]);
}

// U67, the closed world (T069): the reviewed list of every rule the page declares. A rule added, removed or
// changed in user-view.html fails here until this list is reviewed and updated with it. The predicates
// further down check what these values mean (contrast, a visible colour, no dimming, the underline).
// Entries marked `007` were added or changed by 007. The other 21 predate it and are pinned as they stood
// at a3b3579. The maintainer reviewed the list on 2026-10-03 (cycle log, T072).
const STYLESHEET = [
    ['#nr-user-view h1', 'margin: 0 0 .5em; font-size: 1.5em; font-weight: 700'],
    ['#nr-user-view h2', 'font-size: 1.05em; font-weight: 700; margin: 1.25em 0 .35em; padding-bottom: .3em; border-bottom: 1px solid rgba(127,127,127,.35)'],
    ['#nr-user-view .nr-status', 'opacity: .75; font-size: .9em; margin-bottom: .75em'],
    ['#nr-user-view [role="tablist"]', 'display: flex; gap: .4em; margin-bottom: 1em'],
    ['#nr-user-view [role="tab"]', 'padding: .45em 1em; border-radius: 4px; border: 1px solid rgba(127,127,127,.4); background: transparent; color: inherit; cursor: pointer'],
    ['#nr-user-view [role="tab"][aria-selected="true"]', 'background: rgba(127,127,127,.25); font-weight: 700'],
    ['#nr-user-view .nr-filters', 'display: flex; flex-wrap: wrap; gap: .6em 1em; align-items: flex-end; margin-bottom: 1em; padding: .75em 1em; background: rgba(127,127,127,.08); border: 1px solid rgba(127,127,127,.25); border-radius: 6px'],
    ['#nr-user-view .nr-filters[hidden]', 'display: none'], // 011
    ['#nr-user-view .nr-filter', 'min-width: 140px; flex: 1 1 140px'],
    ['#nr-user-view .nr-filter label', 'display: block; font-size: .78em; font-weight: 600; text-transform: uppercase; letter-spacing: .04em; opacity: .7; margin-bottom: .25em'],
    ['#nr-user-view .nr-filter select, #nr-user-view .nr-filter input', 'width: 100%; box-sizing: border-box; padding: .4em .55em; border-radius: 4px; border: 1px solid rgba(127,127,127,.4); background: rgba(0,0,0,.25); color: inherit; font-size: .9em; color-scheme: dark'], // 014
    ['#nr-user-view .nr-filter select', `appearance: none; padding-right: 2em; cursor: pointer; background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='12' height='8' viewBox='0 0 12 8'%3E%3Cpath d='M1 1l5 5 5-5' fill='none' stroke='%23cfd8dc' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round'/%3E%3C/svg%3E"); background-repeat: no-repeat; background-position: right .7em center; background-size: .8em`], // 014
    ['#nr-user-view .nr-filter select option', 'background: #202020; color: #eee'], // 014
    ['#nr-user-view .nr-filter input[type="date"]', 'cursor: pointer'], // 014
    ['#nr-user-view .nr-filter', 'position: relative'],
    ['#nr-user-view .nr-suggest', 'position: absolute; z-index: 20; left: 0; right: 0; top: 100%; margin: .2em 0 0; padding: .25em 0; list-style: none; max-height: 16em; overflow-y: auto; background: #202020; border: 1px solid rgba(127,127,127,.5); border-radius: 4px; box-shadow: 0 6px 18px rgba(0,0,0,.5)'], // 014
    ['#nr-user-view .nr-suggest[hidden]', 'display: none'], // 014
    ['#nr-user-view .nr-suggest li', 'padding: .4em .7em; font-size: .9em; color: #eee; cursor: pointer'], // 014
    ['#nr-user-view .nr-suggest li[aria-selected="true"], #nr-user-view .nr-suggest li:hover', 'background: #24405c'], // 014
    ['#nr-user-view, #nr-user-view .nr-filters, #nr-user-view #nr-panel, #nr-user-view .nr-list, #nr-user-view .nr-row, #nr-user-view .nr-artist-row', 'box-sizing: border-box; min-width: 0; max-width: 100%'],
    ['#nr-user-view .nr-list', 'display: flex; flex-direction: column; gap: .5em'],
    ['#nr-user-view .nr-row', 'display: grid; grid-template-columns: 64px minmax(0, 1fr) auto; overflow-wrap: anywhere; gap: .25em 1em; padding: .7em 1em; background: rgba(127,127,127,.08); border: 1px solid rgba(127,127,127,.25); border-radius: 6px'], // 007
    ['#nr-user-view .nr-cover', 'width: 64px; height: 64px; background: rgba(127,127,127,.18)'], // 007
    ['#nr-user-view .nr-cover img', 'display: block; width: 100%; height: 100%; object-fit: cover'], // 007
    ['#nr-user-view .nr-title', 'font-size: 1.1em; font-weight: 700'],
    ['#nr-user-view .nr-artist a', 'color: inherit'],
    ['#nr-user-view .nr-artist-row a, #nr-user-view .nr-artist-row a:visited', 'color: #00a4dc'],
    ['#nr-user-view .nr-artist-action', 'margin-left: .6em; padding: 0; border: 0; background: transparent; color: inherit; font-size: .82em; text-decoration: underline; cursor: pointer'], // 011
    ['#nr-user-view .nr-artist-row', 'display: flex; align-items: center; justify-content: space-between; gap: 1em; padding: .7em 1em; background: rgba(127,127,127,.08); border: 1px solid rgba(127,127,127,.25); border-radius: 6px'], // 011
    ['#nr-user-view .nr-meta', 'display: flex; flex-wrap: wrap; gap: .4em .8em; align-items: center; font-size: .85em; opacity: .9'],
    ['#nr-user-view .nr-badge', 'display: inline-block; font-size: .72em; font-weight: 700; text-transform: uppercase; letter-spacing: .05em; padding: .18em .55em; border-radius: 10px; background: #3a3a3a; color: #ddd'],
    ['#nr-user-view .nr-badge-state', 'background: #24405c'],
    ['#nr-user-view .nr-actions', 'display: flex; flex-direction: column; gap: .4em; align-items: stretch'], // 007
    ['#nr-user-view .nr-actions button', 'width: 100%; padding: .35em .8em; border-radius: 4px; border: 1px solid rgba(127,127,127,.4); background: transparent; color: inherit; cursor: pointer'], // 007
    ['#nr-user-view .nr-links a', 'margin-right: .6em'],
    ['#nr-user-view .nr-links a, #nr-user-view .nr-links a:visited', 'color: #00a4dc'], // 007
    ['#nr-user-view .nr-links a.nr-source, #nr-user-view .nr-links a.nr-source:visited', 'font-size: .8em; color: #859299'], // 013
    ['#nr-user-view details', 'margin-top: .3em; font-size: .88em'],
    ['#nr-user-view .nr-empty', 'padding: 3em 1em; text-align: center; opacity: .8'],
    ['#nr-user-view .nr-visually-hidden', 'position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0)'],
    ['#nr-user-view :focus-visible', 'outline: 2px solid #52b54b; outline-offset: 2px'],
    ['@media (max-width: 600px) #nr-user-view .nr-actions', 'grid-column: 1 / -1; display: grid; grid-auto-flow: column; grid-auto-columns: 1fr'], // 007
];

test('U67: the stylesheet holds exactly the reviewed rules, so an added, removed or changed rule fails until the list is reviewed', () => {
    assert.deepEqual(stylesheet(), STYLESHEET);
});

/** Every place in `html` that brings a stylesheet: a `<style>` element, or a `<link>` to a stylesheet. */
function styleSources(html) {
    return [...html.matchAll(/<style[\s>]|<link\b[^>]*\brel=["']?stylesheet/gi)];
}

/** Every at-rule in `css`, with its prelude, in source order. */
function atRules(css) {
    return [...css.matchAll(/@[\w-]+[^{};]*/g)].map(([rule]) => rule.trim());
}

/** What is left of `css` once every rule and every `@media` block that `stylesheet()` reads is taken out. */
function unread(css) {
    return css.replace(CSS_BLOCKS, '').trim();
}

for (const [html, expected] of [
    ['<style>a { color: red; }</style>', 1],
    ['<style>a { }</style><p>style</p><style>b { }</style>', 2],
    ['<STYLE media="print">a { }</STYLE>', 1],
    ['<link rel="stylesheet" href="x.css">', 1],
    ['<p class="style">styled</p>', 0],
]) {
    test(`U67 helper: ${JSON.stringify(html)} brings ${expected} stylesheet(s)`, () => {
        assert.equal(styleSources(html).length, expected);
    });
}

for (const [css, expected] of [
    ['a { color: red; }', []],
    ['@media (max-width: 600px) { a { b: c; } }', ['@media (max-width: 600px)']],
    ['@supports not (color: red) { a { b: c; } }', ['@supports not (color: red)']],
    ['@layer x { a { b: c; } }', ['@layer x']],
    ['@media print { @media (max-width: 600px) { a { b: c; } } }', ['@media print', '@media (max-width: 600px)']],
    ['@import url(x.css);', ['@import url(x.css)']],
]) {
    test(`U67 helper: ${JSON.stringify(css)} holds the at-rules ${JSON.stringify(expected)}`, () => {
        assert.deepEqual(atRules(css), expected);
    });
}

for (const [css, expected] of [
    ['a { b: c; } d, e { f: g; }', ''],
    ['@media (max-width: 600px) { a { b: c; } }', ''],
    ['@supports not (color: red) { a { b: c; } }', '@supports not (color: red) {'],
    ['@layer x { a { b: c; } }', '@layer x {'],
    ['a { b: c; } stray', 'stray'],
]) {
    test(`U67 helper: ${JSON.stringify(css)} leaves ${JSON.stringify(expected)} unread`, () => {
        assert.equal(unread(css), expected);
    });
}

test('U67: the page brings exactly one stylesheet, its own <style> element', () => {
    assert.equal(styleSources(PAGE).length, 1);
});

test('U67: the stylesheet\'s only at-rule is the narrow-screen @media the list pins', () => {
    assert.deepEqual(atRules(STYLE), ['@media (max-width: 600px)']);
});

test('U67: the reviewed list accounts for every rule of the stylesheet, so nothing is left unread', () => {
    assert.equal(unread(STYLE), '');
});

/** The `background` shorthand's tokens that are not a colour: images, positions, sizes, repeats, boxes, and `!important`. */
const BACKGROUND_KEYWORDS = /^(none|!important|url\(.*\)|repeat(-[xy])?|no-repeat|space|round|scroll|fixed|local|center|top|bottom|left|right|(border|padding|content)-box|text|auto|cover|contain|-?[\d.]+(%|[a-z]+)?)$/;

/**
 * Whether a declared background shows a colour: once its image, position, size and repeat tokens are set
 * aside, exactly one token is left, and it is a visible colour. ponytail: a function with nested
 * parentheses (a gradient) is not read.
 */
function isVisibleColour(value) {
    const tokens = ((value || '').trim().toLowerCase().match(/[\w-]+\([^)]*\)|[^\s/]+/g) || []).filter(token => !BACKGROUND_KEYWORDS.test(token));
    return tokens.length === 1 && isVisibleColourToken(tokens[0]);
}

/** Whether one colour token can be seen: not `transparent`, not a CSS-wide keyword (which leaves a background transparent or the parent's), and not a zero alpha in any notation. */
function isVisibleColourToken(colour) {
    if (['transparent', 'initial', 'inherit', 'unset', 'revert', 'revert-layer'].includes(colour)) return false;
    const call = /^\w+\(([^)]*)\)$/.exec(colour);
    if (call) {
        const parts = call[1].split(/[\s,/]+/).filter(Boolean);
        return parts.length < 4 || parseFloat(parts[3]) > 0;
    }
    const hex = /^#([0-9a-f]{4}|[0-9a-f]{8})$/.exec(colour);
    return !hex || !/^0+$/.test(hex[1].slice(hex[1].length / 4 * 3));
}

for (const [value, expected] of [
    [undefined, false],
    ['', false],
    ['none', false],
    ['TRANSPARENT', false],
    ['rgba(127,127,127,0)', false],
    ['rgba(127, 127, 127, 0.0)', false],
    ['rgb(127 127 127 / 0%)', false],
    ['hsla(0,0%,50%,0)', false],
    ['#7f7f7f00', false],
    ['#7770', false],
    ['initial', false],
    ['inherit', false],
    ['unset', false],
    ['revert', false],
    ['REVERT-LAYER', false],
    ['transparent none', false],
    ['none transparent', false],
    ['rgba(0,0,0,0) none', false],
    ['transparent no-repeat', false],
    ['url(cover.png)', false],
    ['rgba(127,127,127,.18)', true],
    ['rgb(0,0,0)', true],
    ['#3a3a3a', true],
    ['#333', true],
    ['#7f7f7f80', true],
    ['grey', true],
    ['#3a3a3a no-repeat', true],
    ['rgba(127,127,127,.18) !important', true],
    ['rgb(0 0 0 / .5)', true],
]) {
    test(`U60 helper: ${JSON.stringify(value)} ${expected ? 'is' : 'is not'} a visible colour`, () => {
        assert.equal(isVisibleColour(value), expected);
    });
}

test('U60: .nr-cover declares a 64 by 64 box with a background', () => {
    const cover = declarations('.nr-cover');

    assert.deepEqual([cover.width, cover.height, isVisibleColour(cover.background)], ['64px', '64px', true]);
});

test('U61: a cover image fills the box without stretching', () => {
    assert.equal(declarations('.nr-cover img')['object-fit'], 'cover');
});

test('U66: a card lays out the 64 px cover, then the details, then the actions', () => {
    assert.equal(declarations('.nr-row')['grid-template-columns'], '64px minmax(0, 1fr) auto');
});

test('A11: the List-tab buttons fill one shared column: .nr-actions stretches its buttons, and each is full width', () => {
    assert.deepEqual([declarations('.nr-actions')['align-items'], declarations('.nr-actions button').width], ['stretch', '100%']);
});

test('U59: below 600 px the actions take their own row, in equal columns', () => {
    const actions = declarations('.nr-actions', '@media (max-width: 600px)');

    assert.deepEqual([actions['grid-column'], actions.display, actions['grid-auto-flow'], actions['grid-auto-columns']], ['1 / -1', 'grid', 'column', '1fr']);
});

// US4: WCAG 2 contrast, computed here from relative luminance; no library (FR-010, SC-004).

/** The card background the spec measures against (FR-010, contracts/user-view.md). */
const CARD = '#1c1c1c';

/** WCAG 2 relative luminance of a `#rrggbb` colour. */
function luminance(hex) {
    const [r, g, b] = [1, 3, 5]
        .map(i => parseInt(hex.slice(i, i + 2), 16) / 255)
        .map(c => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

/** WCAG 2 contrast ratio of two `#rrggbb` colours, lighter over darker. Not rounded: WCAG compares the exact ratio with 4.5. */
function contrast(a, b) {
    const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);
    return (light + 0.05) / (dark + 0.05);
}

test('U63: the contrast formula rates white on black at 21, its upper bound', () => {
    assert.equal(contrast('#ffffff', '#000000'), 21);
});

test('U62: the contrast formula rates the browser\'s default link blue on the card below 4.5, the defect the spec reports', () => {
    assert.ok(contrast('#0000ee', CARD) < 4.5, `#0000ee on ${CARD} rated ${contrast('#0000ee', CARD)}`);
});

test('A13: the declared source-link colour has a contrast of at least 4.5:1 against the card', () => {
    const color = declarations('.nr-links a').color;

    assert.ok(color !== undefined && contrast(color, CARD) >= 4.5, `.nr-links a declares ${color}`);
});

// What can reach a source link, and what takes its underline off. Predicates, so each is pinned by a
// table of accepting and rejecting cases before the A14 test relies on it.

/** The ids and classes a source link sits inside, and the attributes it carries: `row()` in user-view.html. */
const LINK_ANCESTORS = ['#nr-user-view', '#nr-panel', '.nr-list', '.nr-row', '.nr-links'];
const LINK_ATTRIBUTES = ['href', 'target', 'rel'];

/**
 * Whether `selector` can match a source link: its last compound is `a`, `*` or bare pseudo-classes, with
 * no class or id and only the link's own attributes, and every id or class of an ancestor compound is one of
 * the link's ancestors. A compound before `~` or `+` is a sibling, so any element may stand there.
 * ponytail: splits on whitespace and commas, so `:is(…)` lists and quoted spaces are not read.
 */
function reachesSourceLink(selector) {
    const { subject, ancestors } = compounds(selector);
    return /^(a|\*)?(\.nr-source|\[[\w-]+[^\]]*\]|:[\w-]+(\([^)]*\))?)*$/.test(subject) && subject !== ''
        && [...subject.matchAll(/\[([\w-]+)/g)].every(([, name]) => LINK_ATTRIBUTES.includes(name))
        && ancestors.every(namesOnlyLinkAncestors);
}

/** The last compound of `selector`, and the compounds before it that must be its ancestors: not those before `~` or `+`, which are siblings. */
function compounds(selector) {
    const parts = selector.trim().split(/\s*([>+~])\s*|\s+/); // compound, combinator (undefined for a space), compound, …
    const subject = parts.pop();
    return { subject, ancestors: parts.filter((part, i) => i % 2 === 0 && !['+', '~'].includes(parts[i + 1])) };
}

/** Whether every id and class in `compound` is one of a source link's ancestors. */
function namesOnlyLinkAncestors(compound) {
    return (compound.match(/[.#][\w-]+/g) || []).every(name => LINK_ANCESTORS.includes(name));
}

/**
 * Whether `declared` turns the underline off or hides it: a `none` line, a `transparent` colour or a zero
 * thickness, through the shorthand or a longhand. ponytail: reads tokens, so a zero-alpha colour function is not read.
 */
function removesUnderline(declared) {
    return hidesLine(declared, ['text-decoration', 'text-decoration-line', 'text-decoration-color', 'text-decoration-thickness']);
}

/**
 * Whether any of `properties` in `declared` holds `none`, `transparent` or a zero length, `!important` or not.
 * A colour function is one token, so a zero channel inside it is not a zero length.
 */
function hidesLine(declared, properties) {
    return properties
        .flatMap(property => (declared[property] || '').trim().toLowerCase().match(/[\w-]+\([^)]*\)|[^\s!]+/g) || [])
        .some(token => token === 'none' || token === 'transparent' || parseFloat(token) === 0);
}

for (const [selector, expected] of [
    ['#nr-user-view .nr-links a', true],
    ['#nr-user-view .nr-links a:visited', true],
    ['#nr-user-view .nr-links a:hover', true],
    ['#nr-user-view .nr-links > a', true],
    ['#nr-user-view a', true],
    ['a:focus-visible', true],
    ['#nr-user-view .nr-row a', true],
    ['#nr-user-view .nr-list a:hover', true],
    ['#nr-user-view .nr-row:hover a', true],
    ['#nr-user-view #nr-panel a', true],
    ['#nr-user-view .nr-row div a', true],
    ['#nr-user-view .nr-links a[href]', true],
    ['#nr-user-view .nr-links :any-link', true],
    ['#nr-user-view .nr-links *', true],
    ['#nr-user-view .nr-meta ~ .nr-links a', true],
    ['#nr-user-view .nr-title ~ .nr-links a:hover', true],
    ['#nr-user-view .nr-cover + div a', true],
    ['#nr-user-view #nr-filters ~ #nr-panel a', true],
    ['#nr-user-view .nr-title ~ .nr-artist a', false],
    ['#nr-user-view .nr-artist a', false],
    ['#nr-user-view .nr-filter a', false],
    ['#nr-user-view [role="tab"]', false],
    ['#nr-user-view .nr-links a[download]', false],
    ['#nr-user-view .nr-links', false],
    ['#nr-user-view .nr-links span', false],
    ['#nr-user-view .nr-links a.other', false],
    ['#nr-user-view .nr-links a.nr-source', true],
    ['#nr-user-view .nr-links a.nr-source:visited', true],
    ['#nr-user-view .nr-links .nr-source:hover', true],
    ['#nr-user-view .nr-links a.nr-source.other', false],
    ['#nr-user-view .nr-links abbr', false],
]) {
    test(`A14 helper: "${selector}" ${expected ? 'can' : 'cannot'} reach a source link`, () => {
        assert.equal(reachesSourceLink(selector), expected);
    });
}

for (const [declared, expected] of [
    [{ 'text-decoration': 'none' }, true],
    [{ 'text-decoration-line': 'none' }, true],
    [{ 'text-decoration': 'none !important' }, true],
    [{ 'text-decoration': 'none solid red' }, true],
    [{ 'text-decoration-color': 'transparent' }, true],
    [{ 'text-decoration': 'underline transparent' }, true],
    [{ 'text-decoration-thickness': '0' }, true],
    [{ 'text-decoration-color': '#00a4dc' }, false],
    [{ 'text-decoration-thickness': '2px' }, false],
    [{ 'text-decoration-color': 'rgb(255 0 0)' }, false],
    [{ 'text-decoration': 'underline hsl(0 0% 50%)' }, false],
    [{}, false],
    [{ color: '#00a4dc' }, false],
    [{ 'text-decoration': 'underline' }, false],
    [{ 'text-decoration': 'underline dotted' }, false],
]) {
    test(`A14 helper: ${JSON.stringify(declared)} ${expected ? 'removes' : 'keeps'} the underline`, () => {
        assert.equal(removesUnderline(declared), expected);
    });
}

test('A16: every rule that reaches a source link and declares a colour keeps 4.5:1 against the card, so hover and focus keep it too', () => {
    const colours = rules().filter(rule => reachesSourceLink(rule.selector) && rule.declared.color !== undefined);
    const below = colours.filter(rule => !(contrast(rule.declared.color, CARD) >= 4.5)).map(rule => rule.selector + ' ' + rule.declared.color);

    assert.deepEqual([colours.length > 0, below], [true, []]);
});

/**
 * Whether `declared` dims what it reaches: an `opacity` below 1, or any `filter` but `none`, `!important` or not.
 * ponytail: reads `opacity` and `filter` only, so a dimming `color-mix()` or `mix-blend-mode` is not read, and an
 * `opacity` written with `calc()` or `var()` reads as not dimming.
 */
function dimsText(declared) {
    const [opacity, filter] = [declared.opacity, declared.filter].map(value => (value || '').replace(/!\s*important/i, '').trim());
    return parseFloat(opacity) / (opacity.endsWith('%') ? 100 : 1) < 1 || !['', 'none'].includes(filter);
}

for (const [declared, expected] of [
    [{}, false],
    [{ color: '#00a4dc' }, false],
    [{ opacity: '1' }, false],
    [{ opacity: '100%' }, false],
    [{ filter: 'none' }, false],
    [{ opacity: '.3' }, true],
    [{ opacity: '0' }, true],
    [{ opacity: '30%' }, true],
    [{ filter: 'brightness(.5)' }, true],
    [{ opacity: '50% !important' }, true],
    [{ filter: 'none!important' }, false],
]) {
    test(`A17 helper: ${JSON.stringify(declared)} ${expected ? 'dims' : 'does not dim'} the text`, () => {
        assert.equal(dimsText(declared), expected);
    });
}

test('A17: no rule that reaches a source link dims it, so hover and focus keep the contrast A16 measures', () => {
    assert.deepEqual(rules().filter(rule => reachesSourceLink(rule.selector) && dimsText(rule.declared)).map(rule => rule.selector), []);
});

/**
 * Whether `selector` can match an element around a source link: its subject is `div`, `article`, `*` or bare
 * pseudo-classes, names only the link's ancestors, and every ancestor compound before it names only the
 * link's ancestors. ponytail: a subject with an attribute selector (`[role="tabpanel"]`) is not read.
 */
function reachesLinkAncestor(selector) {
    const { subject, ancestors } = compounds(selector);
    return !subject.includes('[') && ['', 'div', 'article', '*'].includes(/^[\w*]*/.exec(subject)[0])
        && [subject, ...ancestors].every(namesOnlyLinkAncestors);
}

for (const [selector, expected] of [
    ['#nr-user-view', true],
    ['#nr-user-view #nr-panel', true],
    ['#nr-user-view .nr-list', true],
    ['#nr-user-view .nr-row', true],
    ['#nr-user-view .nr-row:hover .nr-links', true],
    ['#nr-user-view .nr-row > div', true],
    ['#nr-user-view .nr-cover + div', true],
    ['#nr-user-view article:hover', true],
    ['#nr-user-view :hover', true],
    ['#nr-user-view .nr-links a', false],
    ['#nr-user-view .nr-meta', false],
    ['#nr-user-view .nr-status', false],
    ['#nr-user-view .nr-artist', false],
    ['#nr-user-view .nr-filter label', false],
    ['#nr-user-view .nr-filters div', false],
    ['#nr-user-view h1', false],
]) {
    test(`A18 helper: "${selector}" ${expected ? 'can' : 'cannot'} reach an element around a source link`, () => {
        assert.equal(reachesLinkAncestor(selector), expected);
    });
}

test('A18: hover and focus keep the source link\'s background and do not dim the elements around it', () => {
    const backgrounds = rules().filter(rule => reachesSourceLink(rule.selector)
        && (isVisibleColour(rule.declared.background) || isVisibleColour(rule.declared['background-color'])));
    const dimmed = rules().filter(rule => reachesLinkAncestor(rule.selector) && dimsText(rule.declared));

    assert.deepEqual([backgrounds.map(rule => rule.selector), dimmed.map(rule => rule.selector)], [[], []]);
});

test('013: the small MusicBrainz link is set smaller than the Listen links and keeps 4.5:1 against the card', () => {
    const small = declarations('.nr-links a.nr-source');

    assert.ok(parseFloat(small['font-size']) < 1 && small['font-size'].endsWith('em'), `font-size ${small['font-size']}`);
    assert.ok(contrast(small.color, CARD) >= 4.5 && contrast(small.color, CARD) < contrast(declarations('.nr-links a').color, CARD), `colour ${small.color}`);
});

test('A14: a visited source link keeps the same colour', () => {
    assert.equal(declarations('.nr-links a:visited').color, declarations('.nr-links a').color);
});

test('A14: no rule takes the underline off a source link', () => {
    assert.deepEqual(rules().filter(rule => reachesSourceLink(rule.selector) && removesUnderline(rule.declared)).map(rule => rule.selector), []);
});

/**
 * Whether `declared` hides the focus outline: a `none` style, a zero width or a `transparent` colour, through
 * the shorthand or a longhand. ponytail: reads tokens, so a zero-alpha colour function is not read.
 */
function removesOutline(declared) {
    return hidesLine(declared, ['outline', 'outline-style', 'outline-width', 'outline-color']);
}

for (const [declared, expected] of [
    [{ outline: 'none' }, true],
    [{ outline: '0' }, true],
    [{ outline: 'none !important' }, true],
    [{ outline: '0px solid #52b54b' }, true],
    [{ outline: '2px solid transparent' }, true],
    [{ 'outline-style': 'none' }, true],
    [{ 'outline-width': '0' }, true],
    [{ 'outline-color': 'transparent' }, true],
    [{}, false],
    [{ color: '#00a4dc' }, false],
    [{ outline: '2px solid #52b54b' }, false],
    [{ 'outline-offset': '0' }, false],
    [{ outline: '2px solid rgb(82 181 0)' }, false],
    [{ outline: 'none!important' }, true],
]) {
    test(`A14 helper: ${JSON.stringify(declared)} ${expected ? 'removes' : 'keeps'} the focus outline`, () => {
        assert.equal(removesOutline(declared), expected);
    });
}

test('A14: a focused source link shows the focus outline', () => {
    const removed = rules().filter(rule => reachesSourceLink(rule.selector) && removesOutline(rule.declared)).map(rule => rule.selector);

    assert.deepEqual([/solid/.test(declarations(':focus-visible').outline || ''), removed], [true, []]);
});

// 008: the administrator page's own <style> block, which the Unmatched artists table depends on.
const ADMIN_STYLE = /<style>([\s\S]*?)<\/style>/.exec(pageSource('admin.html'))[1];
const ADMIN_SCOPE = '#newreleasesConfigPage ';

/** Every `property: value` the administrator page declares at its top level for `selector`. */
function adminDeclarations(selector) {
    return Object.assign({}, ...rules(ADMIN_STYLE).filter(rule => rule.media === '' && rule.selector === ADMIN_SCOPE + selector).map(rule => rule.declared));
}

// 008 FR-016: one click on a candidate's ID selects all of it, to paste into Jellyfin.
test('a candidate ID selects as a whole', () => {
    assert.equal(adminDeclarations('.nr-id')['user-select'], 'all');
});

// 008 FR-003, FR-010: a step not reached is dimmed, and the screen-reader words take no space on screen.
test('the stylesheet dims a not-reached step and hides the screen-reader words visually', () => {
    assert.ok(Number(adminDeclarations('.nr-step-notreached').opacity) < 1);
    const hidden = adminDeclarations('.nr-sr');
    assert.deepEqual([hidden.position, hidden.width, hidden.height, hidden.overflow], ['absolute', '1px', '1px', 'hidden']);
});

// 008 FR-005, SC-004: a Reason step stays on one line.
test('a Reason step does not wrap', () => {
    assert.equal(adminDeclarations('.nr-reason')['white-space'], 'nowrap');
});

// 008 FR-005, SC-004 (research R7): a line between rows, every cell at the top of its row, the artist left-aligned,
// and the Reason column shrunk to its bulleted steps so How to fix takes the rest of the width.
test('the Unmatched artists table separates rows and sizes its columns', () => {
    assert.equal(adminDeclarations('#nr-unmatched')['border-collapse'], 'collapse');
    assert.match(adminDeclarations('#nr-unmatched tbody td')['border-top'], /solid/);
    assert.deepEqual([adminDeclarations('#nr-unmatched th:nth-child(1)').width, adminDeclarations('#nr-unmatched th:nth-child(2)').width], ['25%', '1%']);
    assert.equal(adminDeclarations('#nr-unmatched tbody td')['vertical-align'], 'top');
    assert.equal(adminDeclarations('#nr-unmatched td > :first-child')['margin-top'], '0');
    assert.equal(adminDeclarations('#nr-unmatched td:first-child')['text-align'], 'left');
});
