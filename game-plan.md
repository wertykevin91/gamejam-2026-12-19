# Nasi Kandar Rush: Game Plan

Legend: **[PROPOSED]** = my suggested default, please approve or change. **[OPEN]** = needs your decision.

## 0. Project
- Unity project at `C:\Users\User\claude-projects\My project`.
- **Current phase: art polish.** The gameplay loop is working. Hand-drawn art is in (see section 2). The stall and the ingredient shapes are still placeholders. Sound is still generated in code.
- Numbers live in `Assets/Resources/game-params.json`, text in `game-text.json`, customers and ingredients in `customers.json`. Edit those, not the code.
- Asset paths also live in `customers.json`: each customer and ingredient has a `sprite` path, and an `assets` block holds the backdrop, tiger, minibus, stall textures, button panel, music and font. Paths are relative to `Assets/Resources`, with no file extension. A missing entry falls back to the old default path.

## 1. Technical
- Built in Unity, exported as WebGL with an `index.html`; deployable and testable in a browser.
- Rendered in 3D, but gameplay is effectively 2D (no complex movement or rigging).
- Light on size and performance: small textures, compressed audio, simple render pipeline, no bloat.
- Saves stage progress (`PlayerPrefs`). Also save the endless-mode high score.
- Read keys by physical position (Unity Input System key codes), not by letter, so other keyboard layouts work.
- In the browser build, block Space and Backspace from scrolling or navigating the page. Unlock audio on the first key press in the menu.

## 2. Art direction
- Style: 1970s-80s Lat (Kampung Boy): hand-drawn nib and brush linework, warm, caricatured, lived-in kampung details.
- Setting: an outdoor kampung street. Customers walk to a yellow minibus and board it when they leave.
- Scene is 3D with flat camera-facing sprites: tiger server, 8 animal customers, Oyen, minibus and a backdrop picture. The stall is still a placeholder block.
- Art is generated one image at a time (about US$0.04 each) and keyed to transparent. Sources and scripts are in `ArtSource/`; unused images go to `ArtSource/archive/`, never deleted.
- UI font: Luckiest Guy (Apache 2.0), white with a black outline. Selected menu items are black on a yellow bar. All new text must use this style.

## 3. Theme
- Culturally Malaysian, focused on Malaysian food.
- The player picks food ingredients as customers walk in.
- Each customer's order must match their character.
- Food choices share similar ingredients, so players get confused.
- Keep ingredients halal-friendly (no pork or alcohol), as nasi kandar is closely tied to Muslim and mamak culture.
- Animal-to-dish pairings, customer variables and the super customer are in section 3a below.

### 3a. Ingredients, customers and Oyen **[PROPOSED]** (all values are starting points to tune in playtesting)

**Ingredients and buttons** (all halal)
- There are 15 ingredients in `customers.json`: nasi, nasi biryani, ayam goreng, daging (beef), mutton, tandoori chicken, lamb shank, sotong, telur, bendi, peria, cabbage, papadam, kuah and sambal. Each has a group (rice, meat, seafood, egg, vegetable, side, sauce). Telur mata was removed.
- Each ingredient has its own shape (placeholder for final art). A new ingredient needs a shape in `BuildSprites`.
- Only 8 are on screen at a time. The **8 button slots are fixed**: the box position, the key and the sound never change.

| Slot | Key | Note |
|---|---|---|
| 1 | Q | C |
| 2 | W | b2 |
| 3 | E | E |
| 4 | R | F |
| 5 | U | G |
| 6 | I | b6 |
| 7 | O | b7 |
| 8 | P | high C |

- **Which ingredient sits on which slot is shuffled for each customer**, when that customer reaches the front of the line. The player must read the labels each time instead of relying on muscle memory. The note stays with the slot, so a given ingredient sounds different from customer to customer.
- Layout rule: the slots always contain every unique ingredient of the current order. The rest are decoys, taken first from the same group as an order ingredient (for example mutton, daging or tandoori next to ayam, peria next to bendi, nasi biryani next to nasi) and then from anything else. No duplicates on screen. This keeps similar-looking choices that cause confusion.
- Repeat ingredients (for example nasi twice) use the same button pressed twice.
- Ingredients you have not used in an order are still valid decoys, so every animal can have a different mix on screen.

**Customer variables** (one data entry per animal, so you can tune each without touching code)
- Patience: seconds the customer waits at the front of the line before leaving.
- Happy bonus %: score modifier while happy (replaces the flat +10%).
- Angry penalty %: score modifier while angry (replaces the flat -10%).
- Base points: 10 points per ingredient in the order.
- Min stage: the first stage in which the animal can appear.

**Mood from patience:** happy for the first 50% of patience, neutral for the next 50%, angry after patience runs out. An angry customer leaves 50% of patience later, with 0 points. Patience starts counting when the customer reaches the front of the line, the same moment as the 5-second speed rule.

**Customers**
- All customer data (patience, happy/angry %, first stage, and orders) lives in `Assets/Resources/customers.json`. Edit that file to tune; the plan does not repeat the values.
- Each animal has **3 possible orders**. One is picked at random when the customer spawns, so players cannot memorise by animal. Both orders for an animal share most ingredients, so the player has to read the bubble.
- Animals: Kancil, Tenggiling, Kenyalang, Memerang, Monyet Belanda, Orang Utan, Beruang Madu, Tapir.
- The bubble shows the dish name only, not the animal name.
- Later stages can multiply every patience value by a number below 1 (for example 1.0 for breakfast down to 0.7 for late night supper) as part of the difficulty ramp.

**Super customer: Oyen (orange cat)**
- Orders need **6 ingredients** (the big reward justifies it), with 3 possible orders, listed in `customers.json`. Patience 10 s, happy +25%, angry -25%.
- Appears from stage 2, about 10% chance per new customer, never more than one on screen. Visibly special (golden glow or sparkle).
- If Oyen is served correctly while happy, the player gets **Double Points for 10 seconds**: every order served in that window scores 2x (the doubling is applied after all the modifiers).
- Serving Oyen while neutral gives just his normal points. Serving him angry gives his normal penalty. No buff in either case.
- The buff shows as a countdown bar on the HUD. A second Oyen served happy during the buff resets it to 10 s (it does not stack). The buff pauses when the game is paused and ends when the round ends.

## 4. Gameplay loop
**Round and timer**
- A timer counts down. The player scores points for each correctly completed order.
- The round ends when the timer runs out.
- Score at or above the round's threshold: advance to the next round. Below it: retry.

**Orders and customers**
- Up to 5 customers are visible. Each shows their order as a bubble above their head.
- The ingredients for an order are shown when that customer is at the front of the line.
- 8 ingredients are on screen at once. An order uses at most 6, and can repeat ingredients.
- Prompts are keyed in using the ingredient keys (section 5).

**Scoring** (all percentages are of the order's base points)
| Event | Effect |
|---|---|
| Wrong ingredient keyed | -25% |
| Discard current selection | -10% |
| Ingredients keyed in the correct order | +10% |
| Order served after more than 5 seconds | only 50% of points |
| Customer happy / neutral / angry | +10% / 0% / -10% |

- All modifiers are added together as percentages of base points, then applied once. Score for an order cannot go below 0.
- The 5-second timer starts when the customer reaches the front of the line.
- Customer mood goes happy → neutral → angry based on how long they have waited (for example, 0-10 s, 10-20 s, 20 s+). Tune in playtesting.
- A wrong key is not added to the selection, so there is nothing to discard. The -25% is charged once per wrong key press.
- Orders are **served automatically** a moment (0.25 s) after the last correct ingredient is keyed, with the ka-ching. There is no serve key. Wrong keys are rejected, so a completed selection is always correct.
- If the player chose a few items and made a mistake, they can discard the current selection (G) at the cost of 10% of base points.

## 5. Controls
| Input | Action |
|---|---|
| Q W E R U I O P | The 8 ingredients, laid out like piano keys |
| G | Discard current selection |
| Backspace | Pause |

- The menu is fully navigable by keyboard. Arrow keys to move, Enter to select, Backspace to go back (consistent with pause).
- The main menu has Classic, Endless and **How to play**, a help screen listing these controls.
- A pressed ingredient button shrinks and gets a yellow outline while held.
- Popups ("Left angry", points) and the pause menu draw above all sprites.

## 6. Game modes
**Classic**
- Difficulty rises through food choices (easier stages need fewer ingredients per order), customer buffs and debuffs, and a higher points threshold in the same amount of time.
- 5 stages, breakfast, brunch, lunch, dinner, late night supper

**Endless**
- Follows classic, but the points threshold keeps scaling.
- Infinite rounds. Each completed round raises the threshold by 25%.
- The player grinds for a high score only.
- Note: 25% compounding becomes very hard after roughly 15 to 20 rounds. I assume that is intended.

## 7. Menu and UI
**Flow**
- The game opens on a menu where the player picks Classic, Endless or How to play.
- On selection, the menu fades out and the game UI fades in. The background is already loaded behind the menu. Customers start walking in when the stage starts.
- Clearing stage 5 in Classic shows YOU WIN! over a hand-drawn picture of the tiger server asleep in bed, smiling (`Art/tiger_sleep`, path in `customers.json`). The HUD is hidden and the standing tiger and his shadow are swapped out until the player goes back to the main menu. The bed's size and position are `scene.sleepHeight`, `sleepX` and `sleepZ` in `game-params.json`.
- Pause offers "end mode" or "reset":
  - End mode shows Game Over, then returns straight to the main menu.
  - Reset restarts the stage.
  - Both ask the player to confirm first.

**Screen layout**
- Top 15%: timer and score.
- Middle: the customer line-up. The food stall is on the left.
- Bottom 25%: the ingredient choices with their keyboard keys. Each shows a shape, the food name and the key.
- The 8 buttons use the painted `blank_panel.png`: the white screen is tinted by the food group, the dark frame stays dark, and the key letter sits in the dark base.
- A horizontal strip of shapes above the buttons shows the current order, so the player does not have to look away from the buttons. It is a rounded box that is only as wide as the current order's pictures (size, gap, padding and corner radius are `ui.recipe*` in `game-params.json`). The shape of a pressed food gets a tick. No numbers and no names in the strip.
- Order bubbles sit in one row above the line-up (dark card, dish name, patience bar).
- A clock tick plays in the last 15 seconds.

**Feedback in the order strip**
- Each food the player has pressed is greyed out, so the remaining ones are obvious. A blue double tick is added when it was pressed in the right position. A food pressed out of order is greyed out with no tick. There is no green tick.
- A wrong key is rejected, buzzes and costs points. It is never added to the selection.

## 8. Sound
- Every key press makes a nice, punchy sound, so the player knows which key they pressed.
- Ingredient keys map to notes: 1, b2, 3, 4, 5, b6, b7, starting with 1 = C.
- The 8th key (P) plays the high 1 (high C). The plan listed only 7 notes for 8 keys.
- Auto-serve: "ka-ching", which tells the player the next order is coming.
- G (discard): paper crumpling.
- Background music: `bgm_gamejam.wav` loops for the whole session, menu included. Path is `assets.bgm` in `customers.json`, volume is `audio.bgmVolume` in `game-params.json`. The file is 12.7 MB, so shorten it if the WebGL build gets too big.
- Prototype: the key, serve and discard sounds are still generated in code until final sound is made.

## 9. Prototype checklist (stock assets)
1. Menu with Classic, Endless and How to play, keyboard navigable.
2. Background scene, a stall, a tiger and customers (hand-drawn sprites).
3. 8 ingredient keys with sound and on-screen labels.
4. Order generation, the line of up to 5 customers, and the order bubble.
5. Scoring, timer, thresholds and the pause menu.
6. Progress saving.
7. WebGL build that runs from `index.html`.

## Open questions summary
1. Oyen's buff: confirm it lasts 10 seconds and doubles every order served in that time (section 3a).
2. Classic mode: round length per stage and the ending (the 5 stages are set).
3. Approve or change each **[PROPOSED]** default above.
