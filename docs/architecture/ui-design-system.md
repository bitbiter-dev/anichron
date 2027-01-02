# UI design system

The tokens, themes and base components every screen of `Anichron.UI` is built from (ADR 0018).

## Stack

- **Tailwind CSS v4** with `tailwind-variants`. Components take `tv` from `src/shared/ui/tv.ts`; its tailwind-merge config reads the size and radius tokens from `tokens.css`, which it would otherwise misread as colours.
- **React Aria Components** for every interactive control but the select row (ADR 0018, "Consequences"); `react-aria`'s hooks (`usePress`) where a control is not a component. Outside `src/shared/ui/`, the `controls` guard in `eslint.config.js` fails a hand-rolled control. Its strings are cut to the catalogs' languages (`@react-aria/optimize-locales-plugin`, in `vite.config.ts`). Only English is in the start bundle; another language loads when shown (`src/i18n/i18n.ts`).
- **A new language** is an entry in `languages()` and `sources()` (`src/i18n/languages.ts`). One with its own catalog also needs the catalog in `src/i18n/locales/` and an entry in `loaders()`.
- **Dates** follow the device's locale (`navigator.language`, passed to `createI18n` in `src/i18n/i18n.ts`), in the Gregorian calendar with Latin digits. Everything else, relative times and plurals included, stays in the catalog's language.
- **Motion** (`LazyMotion` with `domMax`) for the Viewer's swipe and pull to close, a video's pause circle, the sound button's icons and items leaving a selection list; it loads only with the routes that open a Viewer. A story's pop and closing, its year push and the flourishes of Star, Like and Hide use the Web Animations API instead.
- **Icons:** `lucide-react`, one import per icon. A meaningful icon gets a label from the catalog; a decorative one is `aria-hidden`.
- **Browsers:** the browserslist query in `package.json` (ADR 0027). Vite's CSS minify pass lowers the CSS for it, `light-dark()` included; Tailwind's own pass has fixed targets and leaves `light-dark()` alone. So `build.cssMinify` stays on.
- **Fonts:** the system font stack.
- **Class order:** `prettier-plugin-tailwindcss`.

## The look

- Photo-first: warm neutral grey chrome and one accent, lagoon (`accent`), for primary actions, selection and the unseen badge. It is tonal: deep with white text on it in light, bright with dark text on it in dark (`on-accent`).
- About 12 px radius, pill buttons, touch targets of at least 44 px.
- The Viewer is black in both themes. Its Live and burst pills, memory actions and sound button sit on dark grey glass (`player-glass`). The sound button is the return button's round shape, centred on the action pill's line; its icons crossfade with a slight scale.
  - Safari colours its bars from the page's background or the `theme-color`, by version. So both are black while a Viewer covers the page (`colourBars` in `src/shared/theme.ts`, `base.css`).
- A standalone screen (sign-in, `CentredPage`) puts a frosted glass card over a backdrop of colour glows. Fields and buttons on it stay solid. Without blur support the card falls back to a solid surface.

## Tokens

- **Primitives** (`--neutral-*`, `--lagoon-*`, …) are plain CSS variables in `src/shared/ui/tokens.css`. No utility class reads them.
- **Semantic tokens** are the only ones registered with Tailwind (`surface`, `fg`, `accent`, `danger`, `focus`, `player`, …). Tailwind's default palette is cleared, so an off-palette class generates nothing.
- Radius and type size follow the same split. Spacing keeps Tailwind's scale.
- A new kind of colour starts as a semantic token with a value for each theme.
- Glass is one set of utilities in `src/app/glass.css`, built only from tokens; the files that may use `glass-card` or `glass-float` directly are the `glass` exemption in `eslint.config.js`.
  - **Panels** (`glass-card`, `glass-band`, and `glass-bar` for its blur) are fixed: `--panel-fill` and `--panel-backdrop`.
  - **Floating glass** (`glass-float`) follows the user's Glass through `--glass-blur` and `--glass-opacity`, which `<html>` carries (`src/shared/glass.ts`). Unset, they take the default, `--glass-default-*`.
  - **The player's glass** (`player-glass`) always takes the default, on its own darker grey (`--player-fill`), so white text stays readable over a white picture.
  - Floating glass and the player's share one crisp edge, `--shadow-float`, with no setting; the player takes its dark side.
- `glass-band` is the app's one band: full width, the cards' glass fill (`--panel-fill`), lit along its top (`--shadow-band`), without hairlines in dark. Home's recent days and every `Band` sit on it; `band-stripe` tints a striped band's every other row.
- In dark, raised glass is lighter than the page. Text on the floating glass over a page stays readable at every opacity a user can choose.
- **Elevation** is one scale, `--elevation-resting`, `-raised` and `-floating` (`tokens.css`): thumbs, knobs and bands rest, cards are raised, and bubbles (`--shadow-bubble`) float. The floating glass casts its own, in `--shadow-float`.
- **Lifted photos** are only Today's card and the recent days' circles (`photo-card`, `photo-circle`, `src/app/base.css`). The shadow takes the picture's colour from its blurhash (`photoTint`, `src/shared/blurhash.ts`) and crossfades with the picture.
- **Wells** are sunken: the segmented track (`track-well`), text fields (`field-well`, outline kept) and an empty shelf (`shelf-well`).
- A primary button is a slight dome with a close neutral shadow (`dome`), never a glow.
- A round control on glass is `glassButton` (`CloseButton.tsx`): the recent days' Earlier (`EarlierButton`, `features/on-this-day/EarlierButton.tsx`). The bar's slot buttons take the pill's height (`slotButton`, `ReturnButton.tsx`), and every return button is `ReturnButton`, in the app's glass or the player's.
- The cards, bars, band and knob are opaque (`--glass-solid`, the top bar `surface`) under `prefers-reduced-transparency` or without `backdrop-filter`; `player-glass` keeps its own. Safari doesn't support that query, so on an iPhone only Glass's sliders make the floating glass more solid, and nothing does the panels.
- The focus ring and its shapes are the `focus-ring*` utilities in `src/app/focus.css`. The press-in is `pressVariant` (`tv.ts`) over the `press` transition in `src/app/press.css`, or `press-inner` for a picture pressed by the link around it.
- `badge` (`src/app/base.css`) is the unseen badge: `accent` with a gloss, cut out in `--badge-ring` over `surface`. `glass-band` sets `--badge-ring` to its own colour, so the cut-out matches whatever the badge sits on.
- `settings-backdrop` (`glass.css`) is the faint diagonal of the three backdrop tints over the surface, behind Settings and every admin screen (`Backdrop.tsx`). It starts plain, so no edge shows where it meets the status bar; accent text on it is `accent-on-backdrop`.
- `bubble` is the solid fill of a speech bubble or a popover over the page (`InfoButton.tsx`, the account dialog), with `--shadow-bubble`.
- `no-scrollbar` hides a row's scroll bar; Shift and the wheel still scroll it sideways. `photo-scrim` and `photo-caption` keep white text readable on a photo.

## Themes

- Each semantic token is a `light-dark()` of two primitives, so screens need no `dark:` classes.
- A CSS declaration with a gradient that follows the theme uses `var(--gradient-start)` as a stop, which differs between the themes by an invisible amount. Safari at the floor otherwise keeps the old theme's colours after a switch. `lint/theme-gradients.test.ts` finds one in a `.css` file that doesn't, a used token holding a gradient per theme, and gradient utilities in an `@apply`.
- `data-theme` on `<html>` sets `color-scheme` and so overrides the system choice; without it, the device decides.
- The System / Light / Dark choice is stored per device (`src/shared/theme.ts`, which owns the storage key), followed across tabs through the `storage` event, and System when storage is unavailable.
- `/theme-init.js` applies it before first paint: a nested Vite build (`vite.theme-init.config.ts`) of `src/app/theme-init.ts`, because the CSP forbids an inline script. Plugins in `vite.config.ts` emit it into the build and serve it under `pnpm dev`.
- A Light or Dark choice puts a `theme-color` tag without `media` before the per-scheme ones, copying that scheme's colour from its own tag; System removes it.
- `index.html`'s `theme-color` metas and the manifest take the `--color-surface` of each scheme at build: `vite.config.ts` fills their placeholders from `tokens.css` (`src/shared/ui/surface-colours.ts`). Tests take the colours from the tokens too.

## The shell

The signed-in frame, a layout route in `src/app/` (`Shell.tsx`). Login and the forced password change stay outside it.

- **Every screen** has the bottom bar: a floating glass pill on `env(safe-area-inset-bottom)`, or just above the edge without one (the viewport extends under the safe areas, `index.html`), as wide as its equal icon-only tabs (links named by their labels, marked with `aria-current`), centred on the screen. Its items are listed once, in `bar-items.ts`; Admin shows only to an admin.
- **The bottom bar's space is its own:** nothing floats on it. A screen's floating actions go in an `ActionBar` (`ActionBar.tsx`): it sits at `--above-bottom-bar` (`above-bottom-bar`, `src/app/bars.css`), a gap above the bar, and reserves its height at the end of the page.
- **It never hides or moves on scroll,** so what floats above it stays put too. The page doesn't bounce at its ends (`overscroll-behavior-y`, `base.css`): iOS carries fixed and sticky bars along with a bounce.
- **The top bar** shows only on a screen whose `staticData.screen` has a `title`, which it holds. A `screen` without one, Home's included, has just a plain strip behind the status bar (`StatusStrip.tsx`), so no picture runs under the clock.
- **The return button:** a screen with a parent (from `staticData.screen` in `router.tsx`) shows it, round, in the bar's slot, not as a top-bar back control.
- A bottom bar destination has no parent.
- **The bar's slot** (`bar-slot.ts`): the return button, or what a route names as `staticData.slot`. Settings names `account`: a round button (`AccountButton.tsx`) opening a bottom dialog with Change password and Sign out.
- On the narrowest screens, a zoomed phone's included, the tabs narrow, so three tabs still clear the slot (`--tab-width`, `bars.css`).
- **At a page zoom of 200%** a phone is narrower than the `zoomed` breakpoint (`tokens.css`): a row whose labels no longer fit drops its padding, wraps or stacks (`max-zoomed:`).
- **The slot's place** (`slot-row`, `bars.css`): the right end of a row capped beside the pill, on a phone at the screen's right edge. Where the centred pill would come within the floating gap of the slot, it sits at the row's left end instead, gliding between the two (`slot-row-pill`).
- **Titles in the page:** a screen whose `staticData.screen` has no `title` draws its own (`ListTitle.tsx`). Settings and the admin hub are hub pages (`HubPage.tsx`): a screen-reader-only `h1` over the backdrop, under a `Headline`, the greeting or the library's size.
- **The lit tab** (`lit-tab.ts`): the nearest bottom bar destination up the screen's chain of parents, the screen itself included, sits on the knob and is marked as the current page.
  - A route whose screen names no parent can name its tab as `staticData.area` (the story); any other route lights its own path when that is a tab, and none otherwise.
- **The knob** (`shared/ui/knob-place.ts`, drawn by `Pill`): one element behind the tabs, under the lit one, absent when none is lit. It slides over `--duration-base`, so it jumps under reduced motion. It is a neutral tint (`knob`); every tab's icon is `fg`, and the knob alone marks the place.
  - The segmented control's knob is placed the same way: a raised neutral (`segment`) on the sunken track, its word semibold in `fg`.
  - A sideways drag on the bottom bar's pill (`src/app/tab-swipe.ts`) moves it with the finger. The release settles it under the nearest tab, or the next one on a flick, and goes there as a tap would.
- **The top bar's look:** flat and full-width, fixed with its height kept in the flow, running up under the status bar. At rest it is the page colour, like the `theme-color`; once content scrolls under it (`use-scrolled.ts`), it is nearly solid glass (`glass-bar`, `--glass-bar-opacity`).
- **Selection controls** (`SelectControls.tsx`): text buttons at the right of a row right above the thumbnails; in Hidden the row lies over the first section heading's line. While selecting it sticks at the top, below the status bar (`--select-row-top`, `bars.css`), on the page colour, which covers that heading, still read by a screen reader, and the thumbnails passing below.
  - Over a list the selection emptied, the row holds only Cancel.
- **Back rule** (`back.ts`): when the previous history entry is the parent, back goes back in history; otherwise it goes to the screen's first entry and replaces that with the parent. So the return button, Android's back button and Safari's edge swipe agree.
  - Entries with one pathname are one screen.
  - A selection in Hidden or Removed is such an entry over its screen (`selecting`, `use-selection-entry.ts`): every way back ends it first. Entering the route with it never shows a selection (`selection-route.ts`).
- A burst's frames are a history entry of the story's route, its `burst` search param, which the story follows (`frames-entry.ts`). They close by the rule with the story as parent. Entering the route drops the param (`dropFrames`), and so does a forward to a burst the story has moved past.
- A bottom-bar tab follows the same rule with its tab as the target (`use-tab-go.ts`, a tap or a swipe), except a tap or a swipe from Home, which pushes so Home stays below. A tap on a tab whose own path is the current screen does nothing. Paths compare without search; a replace keeps Today's last search.
- On wide screens the same layout is centred at a readable width (`Shell.tsx`).
- **One finger at a time:** in a Viewer, on a list one can select in, on a swipe row and on Home's thumbnail links, no other finger counts while the first is down (`src/shared/first-finger.ts`). A slider's thumb follows only the finger that took it.
- **A long press** selects no text, lifts no link or picture to drag, and shows no preview, callout or menu, except in text fields and `pre`: `src/app/base.css`, guarded by `selection` in `eslint.config.js`. Android's touch menu is stopped outside them in `src/app/long-press.ts`; a mouse keeps its own.

## Motion and focus

- Transition durations are tokens; those declared in `tokens.css`'s `prefers-reduced-motion` block become `0ms` there, the story's fade-in and crossfade not. Looping animations are `none` there, and the story's progress fill (`--animate-story-fill`) steps.
- Motion timing has one home, `tokens.css`. Motion driven from JS reads its durations and easings, and their reduced-motion values (so a video's pause circle cuts), through `motionTiming()` (`src/shared/ui/motion-timing.ts`); a class reads one as `duration-(--token)` or `ease-(--token)`. The `motion` guard in `eslint.config.js` rejects a literal timing elsewhere, Tailwind's named easings included, and `lint/css-motion.test.ts` a literal easing in CSS.
- A control's change of state draws on four motions, each a duration and easing token in `tokens.css` (an `animate-` utility where it enters), cut under reduced motion:
  - **pop** grows in with a slight overshoot (a `linear()` spring): a tick appearing, the Switch thumb landing, the action bar's count changing (its number alone, a `<count>` tag in the label).
  - **shrink** scales down and fades out, quickly: the outgoing tick, and a tile or row leaving Hidden or Removed (`Leaving.tsx`): it shrinks in place, then `layout` closes the gap over `--duration-base`. One that comes back (`src/shared/leaving.ts`) grows into the opened gap; tiles of a new page just appear. Timing comes from `motionTiming()`.
    - A toast leaves through its queue's delayed close (`src/shared/toasts.ts`, `use-leaving-toast.ts`): its card shrinks, its space collapses, and only then does React Aria remove it, so its focus hand-off runs on removal. Motion's `layout` is for the lists only.
  - **rise** fades in moving up: a field's error, a form's status and an alert, replayed when the message changes, and the selection's action bar. The shared `Alert` keeps its `role="alert"` region mounted.
  - **sheet** scales in with a fade, and out the same way: the `Select` list, the info bubble and every dialog, on React Aria's `data-entering` and `data-exiting`. The update notice rises in and out instead, and a dialog's scrim fades.
    - A toast slides up from the bottom bar as it arrives (`animate-toast-in`).
  - A `TickMark` and the thumb are transitions, so a quick toggle reverses; what enters or leaves, the `Select`'s tick included, is a keyframe, but for a list's leaving item and a leaving toast. The focus ring stays instant. The design page's Motion section shows each: a replay button for each, but the `Select` and the info bubble open by hand.
- The classes for what enters and leaves on React Aria's `data-entering`/`data-exiting` (a popover, a dialog and its scrim), and the loaded fade, live in `shared/ui/motion-classes.tsx`.
- A dialog (`Modal`) stays mounted and takes `isOpen`, or its `DialogTrigger`'s state, so it can leave. While it closes it shows what it showed when open (`useDialog` in `shared/use-dialog.ts`, or the screen's own frozen values; a form that starts empty each time is keyed by `shared/use-count.ts`), and its action ignores a press and a submit (`whileOpen`).
- Motion follows it through `MotionConfig reducedMotion="user"`. Drag-select's edge scroll (`src/shared/use-drag-select.ts`) jumps instead of gliding. A Live Photo never plays by itself: in a story only from its button or a hold, in browsing only from its button.
  - The Viewer reads it itself (`src/shared/reduced-motion.ts`): its pull to close shows nothing until the let-go, which cuts, and a swipe that settles cuts instead of gliding.
  - The tab knob still follows the finger; only its settle jumps.
- A pressable control presses in through `pressVariant`, from its React Aria state, so a link to a route, a bottom-bar tab included, is React Aria's `Link` through `RouteLink.tsx`. Home's thumbnail links take it from `usePress`, for the first finger only (`use-first-finger-press.ts`), and hand it to their picture, which alone presses in (`press-inner`).
  - Under reduced motion nothing scales; a primary `Button` keeps its pressed shade (`accent-hover`, `accent-pressed`). No accent text or fill fades on hover or press.
- A loading ring (`loading-ring`) fades in after `--delay-loading-ring`, so a quick load shows none, and stops spinning under reduced motion. An indeterminate progress bar slides a segment (`--animate-progress-slide`); under reduced motion it fills, dimmed.
- An unseen recent day has the `badge` on its circle's top-right edge (`DayCircle.tsx`); a seen day has none. No picture is greyed when seen, and a card carries no seen mark. The loading ring draws over the circle.
- Today's card (`turning.ts`) crossfades over `--duration-crossfade` to the next older memory's thumbnail and its label, wrapping round. It waits for a picture still on its way and leaves out one that failed.
- It stands still on the newest year under reduced motion, and where it is while the tab is hidden, the card has keyboard focus or a story is opening or open; a hover never stops it.
- Today's card and the recent days' circles show the centre of their picture (`thumbnail-crop`, `--crop-thumbnail`).
- A story opened by a tap on one pops out of it once its day has loaded: a stand-in (`PopFrame.tsx`, `src/shared/pop.ts`) moves its box from the pressed thumbnail to the screen, its picture from the crop to contained, while the story stays hidden; its controls and first memory's time wait for the landing.
- Closing moves the stand-in back to the thumbnail's pressed size, its picture to the crop. The thumbnail hides from the pop until the landing, then springs back (`press-inner`, `data-landing`). One store per app (`features/on-this-day/transitions.ts`) owns the steps.
- A story opened without a tap, a tap the story did not ask for, a closing whose thumbnail left the page, and every story under reduced motion fade in and out. One of these pulled down fades from where it was let go, as dimmed as the pull left it (`dims` in `use-swipe.ts`).
  - Under reduced motion a pull cuts instead (`cuts`); Close, Escape and back still fade.
- A story's move to another year group, except by a swipe, pushes the new one in from its side (`Push.tsx`, `shove.ts`) while a frozen, `inert` copy of the last frame slides out. Until it lands the clock, any video and every move wait (`turn` in `story.ts`); Close and Escape still close.
- The bottom bar never moves: the push fades the old memory's bar out where it is and the new one's in, and a swipe toward another year group fades it by the track's distance (`barOpacity` beside the story's `StorySequence.crosses`, `navigation.ts`).
- On such a swipe the title bar travels with the track (`crossingOffset`), and the other year's neighbour carries a frozen one (`FrozenTop`), as the push's leaving frame does.
- Star, pressed on, spins in shaded `player-star`, throwing small stars, and shimmers while on; pressed off, it bursts with a flash into fragments. Like, pressed on, beats: the outline shrinks to a dot and grows back filled `player-like`; pressed off, it twists and breaks in two. Code: `src/shared/reactions.ts`, `src/app/reactions.css`.
- Turning one on also pauses the story until Play or the next move (`pauseUntilMoved` in `story.ts`); the pause button's pause outlasts a move. A burst's frames leave the story as it was.
- Only a press plays one, never a change from data, and a press on the same button while it plays is turned down.
- Hide pulls the viewer's picture (`data-hides` in `ViewerTrack.tsx`) down a curved funnel into the eye, which blinks as it arrives (`funnel` in `reactions.ts`). The memory leaves and Undo shows only once it finishes; until then the clock and any video wait (`hiding` in `story.ts`), a second press does nothing, and a closed story hides nothing. Burst frames do the same.
  - The funnel is cut from the picture as contained in the screen, not from the screen, and every corner is rounded (`pictureSizeOf`, `rowsOf`). A picture that ends above the eye is stretched down into it (`stretch`).
- The pop plays unless motion is reduced (`use-opening.ts`). Whether the year push and the flourishes play is `src/shared/animations.ts`: not under reduced motion or with the user's Year change or Star, like and hide off (Settings → Animations). Off, Star and Like only change colour and Hide acts at once.
- The Animations page previews both in a box over a sample picture: the same `Push`, which has no bar (`shove.ts` pushes without one), between two pictures named Year A and Year B, and a sample pill playing star, like and hide in turn (`ReactionSample`).
- The burst pill sits under the title in Live's place, shows the Layers icon, Burst with the frame count and a chevron, and opens the burst.
- The Live and burst pills and the years-ago line stay visible through a hold that hides the other controls.
- The Live pill shows a turning `player-accent` arc while its video loads (`live-ring`), faded in after `--delay-live-ring` so a quick load shows none, and pulses its icon while it plays (`live-blink`). Under reduced motion the arc stands still and the icon dims.
- A skeleton (`skeleton` utility) fades in after `--delay-skeleton`, so a quick load shows none, then pulses through `--animate-skeleton`; under reduced motion it stands still.
- What replaces a skeleton fades in as it mounts (`loadedMotion`), a cache hit included; under reduced motion it cuts. On This Day's card and day circles cut, so their landing from a story shows.
- Focus is a ring in the text colour, never the accent, and shows only when the last input was a key press; inside a player it is `on-player` (`player-focus`, set by `PlayerDialog.tsx`). A `tv` state takes it from `focusVariant` or `focusVariantOf` (`tv.ts`). A control with the ring does not transition its colours.
  - `src/app/focus-rings.ts` keeps that rule for the whole app: it marks `<html>`, and `focus.css` draws no ring under the mark but a text field's, which is React Aria's alone. A click no key sent, as a screen reader's, counts as no key press: the screen reader draws its own marker.
  - React Aria's own input mode stays as it is, since its focus handling for screen readers reads it. Only its stand-in click for a touch, made when the browser sends none (two fingers, a long touch), is set back to a touch, or Today's card would stand still (`src/app/touch-focus.ts`).
    - That listens on `<html>`, so it runs after React Aria's `document` listener even when React Aria has added that one again after a `beforeunload`.
  - Tap zones and rows draw it inside, rows rounded only at their card's or list's edge and square on a band; a tile, inside the photo over a surface line.
- Interaction state reaches a look only through the style function (ADR 0029).

## Base components

- They live in `src/shared/ui/`. Variant definitions stay in the view; logic goes into a `.ts` module (ADR 0014).
- Which views the design page shows are base components: "Reviewing the look".
- They are form-agnostic: `FormField` connects react-hook-form through `Controller` and passes `field.ref` as `inputRef`, and `FormStatus` takes plain values (a message key, its optional `count`, `retryIn`).
- `AccountName.tsx` is there too but is no base component, since it has no look: it names the account to a password manager in a form that asks only for passwords.
- States are `tv` variants named after React Aria's render props, fed the component's state through `usePinned` (`pinned.ts`), which adds the design page's pinned state. A component the page shows in an interaction state names its part in `Part`; a list item adds its id.
- A caller's `className` goes on the outer element.
- Toasts (`src/shared/toasts.ts`, `Toast.tsx`): one region per layer, because a full-screen modal makes everything outside it inert. The shell's queue is `toasts` in the router context, rendered by `Shell`, so a toast outlives a navigation. A toast is announced politely and lasts a few seconds.
  - A new toast with an action replaces the one showing in its queue; one without an action replaces nothing and is never replaced (`show`).
  - The story renders its own region in its Viewer's children. A browsing Viewer renders none and leaves its caller's: the shell's, or the story's for a burst's frames.
  - The region (`toast-region`, `bars.css`) sits above the bottom bar, or above the control a screen marks `data-floating` (`bars.css`).
  - Each toast has a width of its own (`toast-width`, `bars.css`), wider on a desktop screen. Its text is on the left, and its action is in the text colour, underlined. The Viewer's region takes the dark scheme, because the player is black in both themes.
- **Viewer** (`Viewer.tsx`, its track `ViewerTrack.tsx`, `src/shared/viewer.ts`): the full-screen player of a list of memories (`GLOSSARY.md`).
  - It owns the pull to close, the tap zones and long-press, the keys, the top area (Live and the burst pill), Sound, and the action pill, absent where the mode has no action. A hold pauses and hides the controls only in the story, whose sequence has `pausing`; elsewhere it does nothing.
  - A sideways swipe drags a track of the previous, current and next memory; the drag locks on its first axis. One `<video>` rides over the current memory, and the neighbours are `inert`.
  - A mode supplies a `Sequence` and any extra key, and composes the slots: each neighbour (`ViewerStill`) and the chrome (`ViewerTop`, `ViewerControls`). The story's sequence is `navigation.ts`.
  - `ViewerControls`' `fixed` stays put as the track moves. Its `slot` puts a button at the right end of the action pill's row, by the bar's slot rule (`slot-row`).
  - A burst's frames show their place as dots in `fixed`, a sliding window of them in a long burst (`burst-dots.ts`), and return to the story through the slot.
  - `ViewerTop` keeps its buttons at the top and centres a title of one or two lines on them; Removed's three lines centre their first on them. The pills sit in a row below.
  - The chrome slot gets the track's position, the card, its dimming (`dims`) and whether its closing cuts (`cuts`). The story moves its top and fades its bar with the track, and reads the others for its closing (`use-story-chrome.ts`); while it pops, the whole story stays hidden behind the stand-in (`hiddenWhileGrowing`, `use-entrance.ts`).
  - Each mode's own effects live in what it composes, not in `Viewer`'s props. The exception is `beyond`: both boxes it lays out are the track's own.
  - A burst's frames show the edges of the previous and the next one (`BrowsingViewer`'s `edges`). `beyond`, the stills past the neighbours, makes the track narrow the current picture and stand each neighbour by its own picture's shape. A swipe settles by the distance to the neighbour, measured on release (`use-swipe.ts`).
  - Browsing (`browsing.ts`, `use-browsing.ts`, `BrowsingViewer.tsx`) is the mode of Hidden, Removed, Undated (all through `ListViewer.tsx`) and a burst's frames: no timer, and a Live Photo plays only from Live. A burst never holds a Live Photo (`ingestion.md`, Bursts). Hidden, Removed and Undated open focus on Close; burst frames do not (`closeFocused={false}`).
  - The story and browsing share one playback core (`createPlayback`, `playback.ts`). Each mode keeps its own update loop and navigation. A middle tap pauses a kind that `pauses` (`memoryKind`); in the story, any other kind moves on.
- Modals (`Modal.tsx`): a titled dialog over a dimmed backdrop, opaque with the glass's edge and shadow.
  - It stays mounted, so it can leave ("Motion and focus"): it takes `isOpen` and `onClose`, or sits in a `DialogTrigger` and takes its state. Only the first takes `buttons`.
  - Escape and a tap outside close it, so every modal has a way out. The second tap of a double tap does not (`use-second-tap.ts`). An `alert` one (`alertdialog`) asks before an irreversible action: only Escape or its `buttons` close it, and it focuses the dismiss, the one `autoFocus` allowed. Its action can be disabled.
  - A `locked` one closes only through its `buttons` and focuses the dialog itself.
  - A `bottom` one (the account sheet) sits above the bottom bar on a lighter, blurred scrim, on the bubble's surface, with a close button beside its title.
  - A confirmation is `ConfirmDialog.tsx`, its state `src/shared/use-confirmation.ts`: the caller names a locale prefix (`ConfirmPrefix`) and whether it is an `alert`. Its button's `variant` is a prop, danger unless named.
- Temporary password dialog (`TemporaryPasswordDialog.tsx`): a `locked` modal showing a temporary password once, in a read-only field, under its shown-once sentence and the caller's `note`, with Done and, where the browser has a clipboard, Copy (`src/shared/clipboard.ts`). Copy's outcome shows on the button and is announced inside the dialog.
- Flashback cards (`FlashbackCard.tsx`): a portrait picture box (`data-thumbnail`) of crossfading layers, each labelled bottom right over a scrim. The labels are hidden from screen readers; `name` is screen-reader-only text, so the link is named by its content. The caller words each label, owns the link and tap, and passes `busy` and its `state` (`ThumbnailLink.tsx`).
  - Keyboard focus rings the picture box; busy, the box pulses (`--animate-skeleton`) inside an `accent` outline that fades in after `--delay-loading-ring` (`loading-outline`). Home's row scrolls sideways, the next card peeking in on a phone (`cardPlace`, `OnThisDayPage.tsx`).
- Cards (`Card.tsx`): the glass panel, padded or, for rows, unpadded. `CentredPage.tsx` puts one, with a title and body, over the glow backdrop; its `BusyPage`, the start and sign-out wait, shows the backdrop alone.
- Bands (`Band.tsx`): a titled section on `glass-band`, its heading with an optional info button and an `end` (a count, a root); rows, inset, form or flush, optionally striped.
- Folded lists (`Folded.tsx`, `src/shared/use-folded.ts`): a band's first rows, then Show all and Show fewer at its foot beside an optional action; a list too short to fold shows whole. An empty one says `library.empty`; its caller says when it is empty.
- Swipe rows (`SwipeRow.tsx`, `src/shared/use-swipe-row.ts`, `swipe-row.ts`): a row that slides left on a pointer drag to show its actions, one open at a time (`useOpenRow`). Its lock and flick are the gestures' own (`src/shared/frames.ts`). The actions are real buttons in reading order, and focusing one slides the row open; the row names them in `aria-actions`.
- Two-sided switches (`TwoSidedSwitch.tsx`): a band row with a word on each side of the track, the chosen one in bold; access in success or danger, role in muted.
- Pill actions (`PillAction.tsx`): a screen's deliberate actions, one shape, danger in the danger colour, on the page or in a bubble (`pillActionStyles`).
- Text fields (`TextField.tsx`): a label, the input, an optional description and the error, both tied to the input.
- Form status (`FormStatus.tsx`): a form's alert and its retry countdown.
- Rows (`Row.tsx`): a full-width entry in a card: a link with a chevron and an optional muted summary, a button with an icon and a chevron, or a red button.
- Info buttons (`InfoButton.tsx`): a round ⓘ that opens a short explanation in a speech bubble pointing at it, named after it, on press only. Escape or a tap outside closes it and puts focus back on the button.
- Selects (`Select.tsx`): a labelled React Aria select, controlled like a switch.
- Number fields (`NumberField.tsx`): a labelled React Aria number field with + above and − below, controlled like a switch. Its limits disable the step buttons and clamp a typed value.
- Select rows (`SelectRow.tsx`): a row with its label and the chosen value, over a transparent native `<select>`, so each device opens its own picker (the wheel on iOS). The one control not from React Aria; the value shown is `aria-hidden`, since the select itself is read.
- List titles (`ListTitle.tsx`): the `h1`, an info button and the count at the end. An empty list says so alone, centred (`EmptyList.tsx`).
- Action failures (`actionFailure`, `src/shared/messages.ts`): a failed action's message, keyed like a form's: the screen's own `ErrorCode` map, the shared one, then the screen's fallback.
- Switches (`Switch.tsx`): a row with its label and a track, controlled: it shows the value its caller passes and only reports a flip.
- Sliders (`Slider.tsx`): a labelled React Aria slider with its value beside the label, controlled: it reports every step and, apart, the release or the cancel.
  - A pointer moves it only by a sideways drag of its thumb (`use-thumb-drag.ts`); the track takes none, and a swipe up or down scrolls the page. A drag the browser cancels goes back to where it began, and its caller saves nothing.
  - The keys and screen readers go through React Aria's input, and each step ends as a release does (`endsEachInputChange` in `slider-values.ts` for a screen reader's, which presses no key).
- The glass preview (`GlassPreview.tsx`): the pill, its knob and a toast over a bundled sample picture, in the live glass.
- Skeletons (`Skeleton.tsx`): an `aria-hidden` block in the `skeleton` colour. A screen composes its own skeleton beside the view it stands in for, and marks the region it fills `aria-busy`.
- Each component ships with its first caller.

## Checks

- **Seam 2:** a component is tested through its screen, with axe, and its keyboard use through `user()` (`src/test/time.ts`). jsdom has no colour scheme, so contrast is checked elsewhere.
- **Contrast:** `src/app/tokens.test.ts` checks every semantic foreground and background pair in each theme, panels and floating glass over the page and its glows, the player's glass over black and white, the band over the surface and over Settings' tints, the bubble, and a skeleton against the page and the band; glass over pictures is checked by eye on the design page.
  - `contrast.ts` evaluates the tokens' own declarations, with the glass opacities as the app sets them, an `oklch()` clipped to sRGB.
- **E2E:** axe in both schemes; `e2e/look.spec.ts` checks the theme switch, reduced motion, the focus ring and touch targets, and captures screenshots.
- **VoiceOver**: a screen's hands-on checks (`tools/hands-on/README.md`, "A test or a check") cover these points:
  1. Every control announces its role, name and state.
  2. A field announces its label, and its error when it has one.
  3. An alert that appears is announced without moving focus.
  4. Reading order matches the visual order.
  5. Decorative icons are skipped.

## Reviewing the look

- **Design page:** `/design.html` under `pnpm dev` (`src/design/`), absent from the build. It shows the palette, type scale, glass card and every component state in both themes.
  - It renders inside a router of its own (`DesignApp.tsx`), so a component that reads the router renders there; the unit suite renders it once (`DesignPage.test.tsx`).
  - It renders only real components. A focused, hovered or pressed state is an entry in `src/design/pinned-entries.tsx`, drawn inside `Pinned`; `src/design/pinned.test.tsx` checks each against the component under the real input.
  - Which views it may draw pinned, and what it may reach of a feature: ADR 0029, "Consequences".
  - It imports no style function from a view and writes no state attribute, ring or press class (the `src/design/**` guards in `eslint.config.js`).
  - An overlay that portals renders into its entry's box (`InPlace.tsx`); a modal is shown only by opening it.
- **Under review:** a gitignored `src/design/review.tsx` exporting `Review` renders first, in both themes, at `#under-review`. It is scratch: the pre-commit typecheck reads it, so delete it once the look is confirmed.
- **Look check:** a PR that adds a base component, or changes how something on the design page looks or moves, waits for the maintainer to confirm the look (`look-confirmed`).
  1. In the worktree: `pnpm --dir src/Anichron.UI install`, then `pnpm --dir src/Anichron.UI dev` in the background. No backend, no image.
  2. Put what changed in `review.tsx` and send the maintainer `http://localhost:<port>/design.html#under-review`, the port as Vite prints it.
  3. A look the issue specifies: build it, start mutation, then show it. A loose one: before writing tests, show two or three rough variants, each named after its reading of the issue.
  4. One confirmation per PR. A rejected part is reworked and shown again.
  5. Once the maintainer confirms, in this session or a later one, the agent posts a `## Look` PR comment: `Shown at <sha>.` and the maintainer's words, then runs `scripts/dod.sh apply <pr>`. Never without their words.
  6. A later commit that changes what was shown needs a new `## Look`. Without a current one, the work stops at the draft PR: report it and end, never retry `land.sh`.
- **No Storybook** until there are about 10 base components or a human works on them.
