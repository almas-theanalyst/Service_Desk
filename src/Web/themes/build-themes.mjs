// Compiles the AMS DevExtreme theme bundles and rewrites the compiled CSS from
// px to rem, so the app's single root-font-size density lever rescales
// DevExtreme control internals — grid rows, inputs, buttons — along with the
// rest of the app, not just the chrome around them. SKILL.md §7 requires every
// dimension in rem; a theme measured in px would be the one exception, and the
// one exception is what makes a rule stop being followed.
//
// Two steps, kept separate on purpose:
//   1. The `sass` compile, via its JS API (equivalent to the CLI flags
//      `--load-path=node_modules --no-source-map --style=compressed`). The JS
//      API is used instead of shelling to the CLI binary so the script needs no
//      platform-specific spawn handling (the `.cmd` shim npm installs on
//      Windows cannot be exec'd directly without a shell).
//   2. A PostCSS pass (`postcss-pxtorem`) over each compiled CSS file. This runs
//      on the OUTPUT only — the theme SCSS sources and their `@use` lists are
//      never touched, which is the invariant the bundle comments call out as
//      load-bearing (a missing `@use` entry silently drops those components'
//      styles).
//
// `rootValue: 16` means the transform is scale-1-identity: at the default 16px
// root font-size every converted `Nrem` computes back to exactly the original
// `Npx`. `minPixelValue: 2` deliberately leaves 1px hairline borders as crisp px
// rather than converting them to a fractional rem that could round to a blurry
// sub-pixel line. `mediaQuery: false` leaves px inside `@media` conditions
// alone — those are viewport breakpoints, not sizes, and must not scale.

import { mkdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

import postcss from 'postcss';
import pxtorem from 'postcss-pxtorem';
import * as sass from 'sass';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const webRoot = path.resolve(__dirname, '..');

const bundles = [
  {
    src: 'themes/dx.material.ams.light.scss',
    out: 'public/assets/themes/dx.material.ams.light.css',
  },
  {
    src: 'themes/dx.material.ams.dark.scss',
    out: 'public/assets/themes/dx.material.ams.dark.css',
  },
];

const pxToRem = postcss([
  pxtorem({
    rootValue: 16,
    propList: ['*'],
    minPixelValue: 2,
    mediaQuery: false,
  }),
]);

for (const { src, out } of bundles) {
  const srcPath = path.join(webRoot, src);
  const outPath = path.join(webRoot, out);
  mkdirSync(path.dirname(outPath), { recursive: true });

  const compiled = sass.compile(srcPath, {
    loadPaths: [path.join(webRoot, 'node_modules')],
    style: 'compressed',
    sourceMap: false,
  });

  const result = await pxToRem.process(compiled.css, { from: srcPath, to: outPath });
  writeFileSync(outPath, result.css, 'utf8');
}
