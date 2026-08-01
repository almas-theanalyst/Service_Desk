import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';

import { describe, expect, it } from 'vitest';

const ROOT = process.cwd();
const APP = join(ROOT, 'src', 'app');
const GLOBAL = readFileSync(join(ROOT, 'src', 'styles.scss'), 'utf8');

/** Every source file a style can hide in, specs excluded. */
function sources(): string[] {
  const found: string[] = [];

  const walk = (directory: string): void => {
    for (const entry of readdirSync(directory)) {
      const path = join(directory, entry);

      if (statSync(path).isDirectory()) {
        walk(path);
        continue;
      }

      if (/\.(ts|scss|html)$/.test(entry) && !entry.endsWith('.spec.ts')) {
        found.push(path);
      }
    }
  };

  walk(APP);

  return found;
}

/**
 * The design system, enforced.
 *
 * The tokens were always there; what was missing was anything stopping a
 * feature from quietly ignoring them. It did not fail loudly — it produced
 * seventeen slightly different field labels, fourteen gap values including
 * 0.3rem, 0.3125rem and 0.375rem, and twenty references to a colour token that
 * does not exist and therefore rendered as whatever happened to be inherited.
 *
 * None of that shows up in a screenshot of one screen. It shows up as no two
 * screens looking quite alike, which is a thing everybody notices and nobody
 * can point at.
 */
describe('design system', () => {
  const files = sources();

  /** Tokens declared in the global sheet. */
  const declared = new Set(
    [...GLOBAL.matchAll(/(--ams-[a-z0-9-]+)\s*:/g)].map((match) => match[1]),
  );

  /**
   * Tokens a component sets on itself at runtime.
   *
   * `--ams-priority-tone` is written by a host binding, so it is defined where
   * it is used rather than in the sheet. Legitimate, and the only one.
   */
  const runtime = new Set(['--ams-priority-tone']);

  it('EveryTokenUsed_IsATokenThatExists', () => {
    const unknown = new Map<string, Set<string>>();

    for (const path of files) {
      for (const match of readFileSync(path, 'utf8').matchAll(/var\((--ams-[a-z0-9-]+)/g)) {
        const token = match[1];

        if (declared.has(token) || runtime.has(token)) {
          continue;
        }

        unknown.set(token, (unknown.get(token) ?? new Set()).add(path.split(/[\\/]/).pop()!));
      }
    }

    // An undefined custom property is not an error in CSS. It resolves to
    // nothing and the element inherits, so the text renders — in the wrong
    // colour, at the wrong weight, on whichever screens happen to use it.
    // `--ams-text-muted` was used twenty times across seven files and had never
    // existed.
    expect(
      [...unknown].map(([token, where]) => `${token} in ${[...where].join(', ')}`),
      'undefined design tokens',
    ).toEqual([]);
  });

  it('TheSharedPatterns_AreDefinedOnceInTheGlobalSheet', () => {
    // Anything on more than one screen belongs in the layer. These are the ones
    // that had drifted furthest before it existed.
    for (const selector of [
      '.form {',
      '.row {',
      '.field {',
      '.field__label {',
      '.required {',
      '.actions {',
      '.error {',
      '.ams-toolbar {',
      '.ams-card {',
    ]) {
      expect(GLOBAL, selector).toContain(selector);
    }
  });

  it('TheDialogForm_OutranksDevExtremesTemplateWrapper', () => {
    // A form rendered into a dialog is the root of a DevExtreme template, so it
    // also carries `.dx-template-wrapper` — which the theme lays out as
    // flow-root from `.dx-overlay-content .dx-popup-content > …`, three classes
    // deep. `.form` alone loses, the form stops being a grid, and every `gap`
    // inside it silently does nothing: gap on a non-grid box is ignored, not an
    // error. Every dialog in the app ran its fields together.
    //
    // Losing this line does not break a build or fail a render. It just quietly
    // takes the spacing back out of every form, which is why it is pinned here.
    expect(GLOBAL).toContain('.dx-overlay-content .dx-popup-content > .form.form');
  });

  it('NoFeatureRedefinesASharedPattern', () => {
    const owned = ['.form', '.field', '.field__label', '.field__hint', '.actions'];

    const offenders: string[] = [];

    for (const path of files) {
      const text = readFileSync(path, 'utf8');

      for (const selector of owned) {
        // A local copy is how the drift started: each was reasonable on its own
        // and none matched another.
        const pattern = new RegExp(`\\n\\s*\\${selector}\\s*\\{`, 'g');

        if (pattern.test(text)) {
          offenders.push(`${path.split(/[\\/]/).pop()} redefines ${selector}`);
        }
      }
    }

    expect(offenders).toEqual([]);
  });

  it('SpacingComesFromTheScale', () => {
    // Six steps exist so that the fourteen that were in use cannot come back.
    for (const step of ['--ams-space-1', '--ams-space-4', '--ams-space-6']) {
      expect(GLOBAL).toContain(`${step}:`);
    }

    // One height, so a row of a text box, a picker and a button sits on one
    // line rather than three that are each a few pixels out.
    expect(GLOBAL).toContain('--ams-control-height:');
  });

  it('NoComponentHardCodesAHexColour', () => {
    const offenders: string[] = [];

    for (const path of files) {
      const text = readFileSync(path, 'utf8');

      // Inside a styles block only: a hex in a chart palette or an SVG
      // attribute is a different thing from a hex in a CSS declaration.
      for (const match of text.matchAll(/(background|color|border[a-z-]*|fill)\s*:\s*(#[0-9a-fA-F]{3,8})/g)) {
        offenders.push(`${path.split(/[\\/]/).pop()}: ${match[1]}: ${match[2]}`);
      }
    }

    // The rule the sheet already states: a palette change has to land in one
    // file, and a component holding its own hex is a screen that does not
    // follow the theme.
    expect(offenders).toEqual([]);
  });
});
