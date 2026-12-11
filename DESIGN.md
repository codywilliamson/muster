---
name: Muster
description: A strip bay for coding agents. Glance, see which one needs you, walk over.
colors:
  needs: "oklch(0.8 0.155 70)"
  needs-ink: "oklch(0.2 0.04 70)"
  move: "oklch(0.79 0.135 160)"
  move-tint: "oklch(0.32 0.05 160)"
  move-ink: "oklch(0.88 0.1 160)"
  work: "oklch(0.76 0.11 240)"
  rest: "oklch(0.62 0.012 255)"
  warn: "oklch(0.78 0.14 50)"
  focus: "oklch(0.85 0.12 235)"
  ground: "oklch(0.185 0.011 255)"
  rail: "oklch(0.215 0.012 255)"
  strip: "oklch(0.245 0.013 255)"
  strip-hover: "oklch(0.275 0.014 255)"
  strip-press: "oklch(0.3 0.015 255)"
  edge: "oklch(0.33 0.014 255)"
  ink: "oklch(0.96 0.004 255)"
  ink-2: "oklch(0.82 0.01 255)"
  ink-3: "oklch(0.7 0.012 255)"
  light-ground: "oklch(0.945 0.005 255)"
  light-rail: "oklch(0.975 0.003 255)"
  light-strip: "oklch(0.995 0.001 255)"
  light-edge: "oklch(0.86 0.007 255)"
  light-ink: "oklch(0.2 0.015 255)"
  light-needs-text: "oklch(0.5 0.12 60)"
  light-move: "oklch(0.52 0.12 160)"
  light-work: "oklch(0.52 0.14 245)"
typography:
  headline:
    fontFamily: "system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif"
    fontSize: "1.375rem"
    fontWeight: 700
    lineHeight: 1.4
    letterSpacing: "-0.015em"
  title:
    fontFamily: "system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif"
    fontSize: "1.125rem"
    fontWeight: 650
    lineHeight: 1.25
    letterSpacing: "-0.01em"
  state:
    fontFamily: "system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif"
    fontSize: "0.9375rem"
    fontWeight: 750
    lineHeight: 1.15
    letterSpacing: "-0.005em"
  body:
    fontFamily: "system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 400
    lineHeight: 1.4
  label:
    fontFamily: "system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif"
    fontSize: "0.8125rem"
    fontWeight: 650
    lineHeight: 1.4
  data:
    fontFamily: "ui-monospace, 'Cascadia Mono', 'SF Mono', Menlo, Consolas, 'Liberation Mono', monospace"
    fontSize: "0.8125rem"
    fontWeight: 400
    lineHeight: 1.4
    fontFeature: "tabular-nums"
  clock:
    fontFamily: "ui-monospace, 'Cascadia Mono', 'SF Mono', Menlo, Consolas, 'Liberation Mono', monospace"
    fontSize: "1rem"
    fontWeight: 650
    lineHeight: 1.15
    fontFeature: "tabular-nums"
rounded:
  chip: "2px"
  strip: "3px"
  cluster: "4px"
  palette: "6px"
spacing:
  "1": "0.25rem"
  "2": "0.5rem"
  "3": "0.75rem"
  "4": "1rem"
  "5": "1.5rem"
  "6": "2rem"
components:
  strip:
    backgroundColor: "{colors.strip}"
    textColor: "{colors.ink}"
    rounded: "{rounded.strip}"
    height: "6.25rem"
  strip-hover:
    backgroundColor: "{colors.strip-hover}"
  strip-press:
    backgroundColor: "{colors.strip-press}"
  state-block-needs-you:
    backgroundColor: "{colors.needs}"
    textColor: "{colors.needs-ink}"
    typography: "{typography.state}"
    width: "7.75rem"
    padding: "0.75rem"
  state-block-your-move:
    backgroundColor: "{colors.move-tint}"
    textColor: "{colors.move-ink}"
    typography: "{typography.state}"
    width: "7.75rem"
    padding: "0.75rem"
  state-block-working:
    backgroundColor: "{colors.strip}"
    textColor: "{colors.ink}"
    typography: "{typography.state}"
    width: "7.75rem"
    padding: "0.75rem"
  state-block-standing-by:
    backgroundColor: "{colors.ground}"
    textColor: "{colors.ink-3}"
    typography: "{typography.state}"
    width: "7.75rem"
    padding: "0.75rem"
  chip:
    backgroundColor: "{colors.strip}"
    textColor: "{colors.ink-2}"
    typography: "{typography.data}"
    rounded: "{rounded.chip}"
    padding: "0 0.4rem"
  tool-button:
    backgroundColor: "{colors.rail}"
    textColor: "{colors.ink-3}"
    rounded: "{rounded.strip}"
    size: "1.75rem"
  segment:
    backgroundColor: "{colors.rail}"
    textColor: "{colors.ink-3}"
    typography: "{typography.label}"
    padding: "0.2rem 0.65rem"
  segment-on:
    backgroundColor: "{colors.ink}"
    textColor: "{colors.ground}"
  palette:
    backgroundColor: "{colors.rail}"
    textColor: "{colors.ink}"
    rounded: "{rounded.palette}"
    width: "38rem"
  palette-option-active:
    backgroundColor: "{colors.strip-hover}"
    textColor: "{colors.ink}"
    rounded: "{rounded.strip}"
    padding: "0.4rem 0.5rem"
---

# Design System: Muster

How this file was written: scanned from the finished interface (`web/src/styles/*.css`, `web/src/render/*.ts`, `web/index.html`) after the motion work. The owner did not sit the naming interview, so the North Star name, the color names and the named rules are the author's wording for what the code already does. Treat the names as inferred and the values as read.

## Overview

**Creative North Star: "The Strip Bay"**

Muster is a flight-progress strip board, the tool an air-traffic controller uses for the same job: many things in motion, one person, and the question "which one is mine to act on now". Every session is one strip. Strips are racked into four bays by how much they need you, loudest at the top. You read the top of the rack, not the cards.

It is an operating surface. It lives on a second monitor in a dim room, or in a background tab, and it is glanced at. So it is dense, flat and quiet: a graphite ground, crisp low-radius strips, one solid block of state color at the head of each strip, system type, mono for anything an agent typed or a clock counted. Color is spent on state and nowhere else. The light theme is a daylight desk version drawn on purpose, not the dark one inverted.

Motion is part of how the board reports, and it follows one rule: if you can see it, a change moves; if you asked for less motion, it fades in place; if the tab is hidden, nothing animates and the change is tagged when you come back. Nothing loops except the breathing mark on a working session.

**Key Characteristics:**
- Four bays in a fixed order: needs you, just finished, working, standing by. Empty bays disappear.
- One strip per session, three zones: state block, who and what, instruments.
- State is carried three ways at once: a glyph silhouette, a word, and a color.
- Every line on a strip is single and truncated, so live updates never change its height.
- Flat. Depth is tone and a hairline edge; shadows are for the two things that float.
- Motion on transform and opacity only, timed from one set of tokens.

## Colors

Graphite neutrals with a faint blue cast (hue 255, chroma under 0.015), and four state hues that are never used for decoration.

### Primary
- **Summons Amber** (`needs`): the needs-you state. It fills the state block solid, edges the strip, colors the sparkline, and is the ring that leaves a strip when it starts needing you. The only color allowed to fill a large area. Text on it is **Amber Ink** (`needs-ink`). In the light theme, amber text on a pale ground uses the darker `light-needs-text`.

### Secondary
- **Done Green** (`move`, with `move-tint` behind and `move-ink` on top): a turn just finished and it is your move. A tinted block, never solid, so it sits clearly under amber.
- **Working Blue** (`work`): the glyph and sparkline of a session at work. No fill at all.

### Tertiary
- **Rest Gray** (`rest`): the glyph of a session standing by.
- **Pressure Orange** (`warn`): a context meter past 80%, a lost link, a failing reader. Always with words or a changed shape next to it.
- **Focus Sky** (`focus`): the keyboard focus ring, the palette's caret and match underline. Not a state.

### Neutral
- **Ground** (`ground`): the page, and the inside of the search field.
- **Rail** (`rail`): the header, the `?` panel, the palette, the map's detail card. One step above ground.
- **Strip** (`strip`, `strip-hover`, `strip-press`): a strip at rest, under the pointer, and pressed.
- **Edge** (`edge`): every hairline border and the empty track of a meter.
- **Ink, Ink 2, Ink 3** (`ink`, `ink-2`, `ink-3`): titles; secondary text and activity lines; labels, ages and quiet text. Ink 3 is the floor, and it holds 4.5:1 on strip and rail.

The fleet band on the Map has one hue per agent (`--agent-*` in `tokens.css`). They are data colors for that one chart, kept off the four state hues, and are not part of the interface palette.

### Named Rules
**The Spent-On-State Rule.** A hue means a state. If a new element is not reporting needs you, done, working, standing by, a warning or focus, it is drawn in neutrals.

**The Never-Color-Alone Rule.** Every state also has its own glyph silhouette (diamond with a bar, disc with a check, ring with a core, ring with a rest bar) and its own word. Remove the color and the board still reads.

## Typography

**Body Font:** the system UI face (`system-ui`, then Segoe UI, Roboto, Helvetica Neue, Arial)
**Label/Mono Font:** the system mono face (`ui-monospace`, then Cascadia Mono, SF Mono, Menlo, Consolas)

**Character:** One sans family carries everything a person named or the product says. Mono is reserved for what a machine produced or measured: tool lines, branches, commands, token counts, durations.

### Hierarchy
- **Headline** (700, 1.375rem, -0.015em): the heading of an empty state. The only large type on the page.
- **Title** (650, 1.125rem, line-height 1.25): a session's title on its strip. The biggest thing on a strip after the state block.
- **State** (750, 0.9375rem): the state word in the state block ("Needs you").
- **Body** (400 to 600, 0.875rem): project names, tally labels, panel text. Prose is capped at 62ch.
- **Label** (650, 0.8125rem, Ink 3): bay headings, panel headings, filter options. Sentence case, never uppercase.
- **Data** (mono 400, 0.8125rem and 0.75rem, tabular numerals): activity lines, branches, trail steps, context counts.
- **Clock** (mono 650, 1rem, tabular numerals): the age in the state block, the number you read second.

### Named Rules
**The Machine-Speaks-Mono Rule.** Mono is for code, data and measurement only. A label or a heading in mono is a mistake.

**The One-Line Rule.** Every text line on a strip is one line with an ellipsis and a `title` carrying the full text. A strip's height never depends on its content.

## Layout

The page is a sticky rail over a single column of bays. The rail holds, in order: brand, Board/Map switch, the tally (a glyph and count per bay), reader warning, search, agent filter, link status, tools. It wraps to more rows on narrow screens instead of hiding anything.

Each bay is a small heading with a count, then a grid of strips: `repeat(auto-fill, minmax(min(100%, 36rem), 1fr))` with a 0.75rem gap, so strips flow into as many columns as fit and are never narrower than 36rem until the screen is. Bays are 1.5rem apart. The page pads 1.5rem and caps at 120rem.

A strip is a three-column grid: a 7.75rem state block, a flexible body, a 10rem instrument column. Its minimum height is 6.25rem. Below 30rem wide the state block becomes a band across the top and the instruments a row at the bottom. The drawer spans all three columns and names each section in the state column's gutter.

The Map lays each project out as a cluster with computed positions (`map-layout.ts`): a hub top left, sessions hung off a bus, subagents as satellites beneath. Positions depend only on order and counts, so a state change moves nothing there.

Spacing comes from a six-step scale, 0.25rem to 2rem. Density at rest is fixed: a feature that needs room opens a drawer, a panel or the palette. It does not make strips taller.

## Elevation & Depth

Flat by default. Layers are told apart by tone (ground, rail, strip) and a 1px edge. A strip carries only a hairline of shadow to lift it off the ground, and a strip that is standing by loses even that and goes transparent, which is how it recedes.

### Shadow Vocabulary
- **Strip lift** (`box-shadow: 0 1px 2px oklch(0 0 0 / 0.18)`): strips and map nodes at rest.
- **Floating panel** (`box-shadow: 0 6px 20px oklch(0 0 0 / 0.3)`): the `?` panel and the map's detail card.
- **Palette** (`box-shadow: 0 18px 48px oklch(0 0 0 / 0.38), 0 2px 6px oklch(0 0 0 / 0.2)`): the one modal, the highest thing on the page.

### Named Rules
**The Two-Floaters Rule.** Only panels that sit over the board get a real shadow. Nothing on the board itself is raised, and nothing is raised on hover.

## Shapes

Low radius and hairlines: strips at 3px, chips at 2px, clusters at 4px, the palette at 6px. The only round things are glyphs, status dots and map satellites (pill-shaped, to read as smaller than a session). Borders are 1px in `edge`; a dashed edge means absent, unavailable or empty (the empty-state ghost strip, a blocked bell, the drawer's section rules, a finished subagent).

The four glyphs are the system's signature shapes: a diamond with a bar is the one shape that points at you; a disc with a check is done; a ring with a core is working, and the core breathes; a ring with a rest bar is standing by. They are authored inline SVG in one 24px box and one weight, and they appear at every size: strip, tally, map node, palette row, favicon.

## Components

### Strip
The unit of the board. A click or `Enter` copies the session's folder path.
- **Shape:** 3px radius, 1px edge, strip lift.
- **Zones:** state block (glyph, state word, age), body (title, project on branch, activity line), instruments (agent and model, 30-minute sparkline, context meter).
- **States:** hover and press step the background (`strip-hover`, `strip-press`). Focus is a 2px `focus` outline at 3px offset. `j` and `k` fly a copy of that ring from the last session to the next in 130ms, and the real outline takes over when it lands.
- **Per bay:** needs you has an amber edge and a solid amber block; your move a green-tinted block; working a plain block with a blue breathing glyph; standing by a transparent strip with Ink 3 text.
- **Motion:** when the board's shape changes, strips glide to their new place (340ms, `ease-move`). The strip that changed bay sets off first and rides above the others; the strips making room follow in a ripple of 6ms steps. A new session fades and settles in over 220ms; a gone one fades out as an inert copy. Nothing on a strip animates when only its text changed.
- **Signals:** needs you sends a ring outward from the strip twice while the glyph knocks twice (1400ms in all). A finished turn closes a green ring inward once while the check settles (700ms). They differ by direction and count, so they read without color.
- **Changed while away:** a small tag on the strip's top edge for 8 seconds after the tab comes back, or until you point at or focus the strip.

### State block and glyph
The head of the strip and the loudest element in the system. 7.75rem wide, state word at 750 weight over a mono clock. Colors per bay are in the frontmatter. State color does not fade between states: the strip's travel and its signal carry the change.

### Chips (resume, trail, subagents)
Small bordered buttons in mono (2px radius, 1px edge, Ink 2). Hover brightens text and border; press scales to 0.94 in 80ms. The trail and subagent chips carry a caret that turns when the drawer is open. The resume chip confirms a copy in place: its arrow becomes a check and its word becomes "copied" for 1.6 seconds, in the same width.

### Drawer
One drawer under a strip: the trail, then subagents. It opens with real height (a grid row from 0fr to 1fr, 340ms), so the strips below move with it, and its rows fade in 24ms apart. A new trail step pushes the list down one row instead of replacing it. It stays open through updates.

### Rail controls
- **Segments** (Board/Map, agent filter): joined buttons in one bordered box. The Board/Map selection is an ink fill with ground text; the filter selection is a `strip-hover` fill with ink text at 600.
- **Tool buttons** (palette, bell, `?`): 1.75rem squares, 1px edge, Ink 3 glyph. Hover goes to ink with an Ink 3 border. The bell fills when on, and is dashed and struck through when the browser can't notify. It swings once when turned on.
- **Tally:** a glyph, a count and a word per bay. A count rolls 8px to its new value, up when it grew and down when it shrank; a zero drops to Ink 3.
- **Search:** a ground-colored field with a `/` hint; focus draws the focus outline on the whole field.
- **Link:** a dot and a word. Down is a hollow orange ring with a sentence, and the board dims to 55% and desaturates over 400ms; coming back rings the dot once.

### Command palette
The one modal, because typing into it needs the keyboard to itself. `Ctrl+K` or `Cmd+K`, or the prompt button in the rail.
- **Shape:** 38rem wide, 12vh from the top, rail background, 6px radius, palette shadow, a 62% ground scrim behind.
- **Field:** 1rem text, no box; a 2px `focus` line under it. A combobox over a listbox, with `aria-activedescendant`.
- **Rows:** bay glyph, title over "project on branch · agent", state and age in mono on the right. Commands use a chevron and a second line saying what they act on. The active row is filled `strip-hover` with a 1px Ink 3 outline. Matches are bold ink with a 2px `focus` underline.
- **Motion:** opens from the button that opened it (scale 0.96 to 1 and a fade, 220ms); dismissing fades in 130ms; choosing closes at once, so the jump is the next thing you see.

### Panels
The `?` panel and the map's detail card: rail background, 1px edge, 3px radius, floating-panel shadow. The `?` panel grows out of its button. Neither is modal; the board stays live behind them.

### Map nodes
A pocket strip: a 2.6rem state head and three short lines. Needs you adds an amber edge and a 3px amber halo. Nodes and their links ease to new positions over 340ms when the layout really changed, and a node plays the same needs-you and done signals as a strip. Switching between Board and Map cross-fades the page while the session you were on travels to its place in the other view.

### Motion tokens
All in `web/src/styles/tokens.css`, read by CSS and by `web/src/motion/tokens.ts`.

| token | value | for |
|---|---|---|
| `--dur-press` | 80ms | a control giving under the pointer |
| `--dur-fast` | 130ms | hover, focus travel, a panel closing, a confirmation appearing |
| `--dur-base` | 220ms | arrive, leave, rolling counts, a panel opening |
| `--dur-move` | 340ms | travel between places, the drawer, the meter |
| `--dur-slow` | 400ms | the whole scene: link down and back |
| `--dur-signal` | 1400ms | the needs-you mark; a held signal that blocks nothing |
| `--dur-breathe` | 2.8s | the working loop, the only loop |
| `--stagger` | 24ms | rows appearing as a list, capped at six steps |
| `--ease-out` | `cubic-bezier(0.16, 1, 0.3, 1)` | arrivals |
| `--ease-move` | `cubic-bezier(0.3, 0, 0.1, 1)` | travel |
| `--ease-exit` | `cubic-bezier(0.4, 0, 1, 1)` | exits |
| `--shift-1..3` | 4px, 8px, 16px | how far a fade slides; all 0px under reduced motion |

## Do's and Don'ts

### Do:
- **Do** rank by attention. Anything that needs the user goes above anything that doesn't, and amber is the only solid fill.
- **Do** give every state a glyph and a word along with its color.
- **Do** keep every strip line to one truncated line with the full text in `title`.
- **Do** move things only when they changed, on transform and opacity, with the tokens above. Measure only when the board's shape changed (`boardShape`).
- **Do** give every movement a still version under `prefers-reduced-motion`, and make sure the still version carries the same fact.
- **Do** put session-controlled text into the page with `textContent` or `setAttribute`.
- **Do** draw icons as inline SVG in the existing 16px and 24px boxes with round caps.

### Don't:
- **Don't** use a state hue for decoration, branding or emphasis.
- **Don't** add a loop. The breathing core on a working session is the only one, and it pauses when the tab is hidden.
- **Don't** animate layout properties. The drawer's grid row is the one exception, bounded to one strip for 340ms.
- **Don't** fade state colors between states on strips: twenty blocks repainting every frame is what the travel and the signal replaced.
- **Don't** raise things on hover, add shadows to strips, or round corners past 6px.
- **Don't** put a thick colored border on one side of a card, row or callout.
- **Don't** set labels or headings in mono, or in uppercase.
- **Don't** make a strip taller at rest. New information goes in the drawer, a panel or the palette.
- **Don't** add a second modal. The palette is the only place the page takes the keyboard away.
- **Don't** put real paths, names, session ids, titles or prompts in a tracked file or a screenshot. Mock data only.
