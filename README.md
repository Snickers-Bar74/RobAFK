# RobAFK

RobAFK is a Windows x64 popup for ROB RUN. It includes a six-table farming macro with visual harvest checks, automatic deposits, a return walk and an optional overnight timer.

The [RobAFK website](https://sidebit.no/robafk/) has a feature tour, a six-table farming demo and help.

## Download and start

1. **[Download RobAFK.exe for Windows x64](https://github.com/Snickers-Bar74/RobAFK/releases/latest/download/RobAFK.exe)** or [read the release notes](https://github.com/Snickers-Bar74/RobAFK/releases/latest). If upgrading, exit the old copy from the tray before replacing the EXE. Keep your existing settings and routes in `%LOCALAPPDATA%\RobAFK`.
2. Open **RobAFK.exe**. The route is embedded. Opening the app leaves playback stopped. The popup requires Microsoft Edge WebView2 Runtime.
3. Stand in your usual starting corner and face the wall. Close menus and chat. The built-in room expects six Grow Tables and a Large Nightstand in the same layout.
4. Press **F5** or click **Start farming** and hold still through the countdown. Watch the first trip. The app sends game inputs and can move harvest bags to storage. **F8** stops everything.

![The built-in Six tables macro in Autopilot](docs/autopilot.png)

New profiles open directly on **Six tables**. Existing profiles keep their selected room. Click the room name to switch, or open **Macros → Saved routes** and select the built-in macro. Both entries use the same Autopilot route. No recording or calibration is needed for a matching setup.

RobAFK scales the game view to the saved reference size and converts inventory targets back to game pixels. It checks centered, stretched and edge-aligned layouts. Stop and restart the run after resizing the game. Different HUD scaling, camera sensitivity, field of view or furniture placement can still prevent a match.

Fresh runs check the starting corner first. If the view differs on another PC, RobAFK can save a stable match using the wall and compass. If it cannot confirm the view, face the starting wall near **208°** in the built-in room and choose **Use this corner & start**. **Options → Reset corner** clears the saved view on this PC.

Opening the executable again brings back the existing popup. The × hides it. Right-click the tray icon to exit. Drag the top bar to move it.

## Themes

Open **Settings** to preview **Blackout**, **Winter** or **Classic**, then choose **Save settings**. The back arrow discards the preview. Blackout is the default. Profiles that had Winter switched off stay on Classic.

**Blackout** is black with white lettering. Snow settles on the tops of the buttons and the headline. Sweep the pointer through it to brush it off, and it slowly builds up again. The popup grows and shrinks from the bottom edge when a run starts, waits, stops or opens another page. While a run waits, the headline shows the time left. If a table fails, it names the table.

**Winter** has the mountain scene and a snow cap on the farming button. **Classic** has neither snow nor scenery.

Turn off **Falling snow** to stop the flakes. The snow that has settled stays. Snow pauses while the popup is hidden, and calibration images stay clear of it. With reduced motion enabled in Windows, the flakes stay still and pages change without moving.

## Offline farming checks

Run `node Tests/PopupMotion.mjs <playwright-directory>` with an existing Node project that has Playwright installed and Chrome available. This renders the embedded popup offline with a simulated host. It checks Blackout page changes, snow continuity, harvest progress, the completion checkmark, manual payout preview and history in both motion settings. The Windows CI job installs its own test dependency in the runner’s temporary folder.

Run `dotnet run --project Tests -c Release -- --simulate` to replay 10,000 synthetic six-table routes. The runner receives a simulated clock and records key events in memory. Each case also checks a separate harvest indicator trace and a bag and storage valuation, including partial and stale scans. Failures print the seed and case number. The interruption frequency is deliberately high to exercise recovery. It does not estimate live farming success or earnings.

## Net worth

While entering a snapshot, the solo preview shows the estimated payout and the extra dollars earned from eligible loot. Background scans keep the chart up to date without closing the form. Open **History** to compare saved bonuses. The bonus is separate from the underlying balance.

Open **Net worth** from Autopilot or Macros. Choose **Enable auto-scan**, return to ROB RUN and open your **Large Nightstand**. Keep both dollar amounts visible and still for a second. Scanning also works during farming and while the popup is hidden. Use **Add snapshot** to enter the two amounts yourself if the headings or digits are hard to read.

The total covers your Bag and **one Large Nightstand**. Always use the same nightstand. Identical containers share a heading, so opening a second one replaces the storage balance. Other storage, cash and equipment are not added separately. The timestamp shows when the displayed values were recorded. Opening just your Bag leaves the last pair in place.

Auto-scan starts off. It reads a narrow strip of the focused game window locally and requires matching readings of both totals. With solo estimates enabled, it also reads the visible grids when recording a snapshot. It saves no screenshots. Check the numbers against the game, especially after changing HUD scale. Transfers with an unchanged total update the breakdown in place. The chart shows successive changes in order, with the difference measured from the first retained total.

**History** keeps up to 250 changes in `%LOCALAPPDATA%\RobAFK\net-worth.json`. **Clear history** asks for confirmation and turns scanning off. Switching off Auto-scan alone keeps your history.

![Net worth with example manual entries](docs/net-worth.png)

## Keys

**Keys** on the home screen lists every room key and keycard, the room it opens, how much loot always spawns there and how many Mini Drills to bring. Safe Keys are left out.

Keys in your Bag get a check mark. Choose **Scan bag**, then open your Bag in ROB RUN and hold still for a second. Scroll down if you have more keys. With **Stack prices** on, the marks also update whenever you open your Bag.

The figures cover loot that always spawns, at normal sell prices, as [robrun.city](https://robrun.city/keys) read it from the 18 December 2026 game build. They are minimums: safes, cabinets and cargo add random loot on top, and nobody has published the odds. **Random** means nothing worth counting is guaranteed. The bank keycard opens the gold vault, which sits behind the main vault, so you need the big Drill first. The police armory also has three cargo boxes worth $120,000 each, which aren't included. You may need the Police Station locked room key to reach it. RobAFK only reads the screen here and never sends input. Your last list is kept in `%LOCALAPPDATA%\RobAFK\keys.json`.

## Stack prices

**Solo +50%** estimates the sale of recognized, visible loot with a catalog price and readable quantity. Cash, armor plates, wearable vests, AFAKs, injectors, painkillers, ammo, grenades and launcher shells contribute $0 to the estimate. Police badges still qualify. Off-screen, unidentified and custom items are omitted. A $35,000 balance with $25,000 of cash and supplies and $10,000 of eligible loot gives a $15,000 Solo total. When the balance is unreadable, the estimate uses your configured prices for visible qualifying stacks. Half dollars round up.

The **Net worth** screen estimates the combined Bag and Large Nightstand payout. For manual snapshots, enter the total value of cash and excluded supplies already included across both balances. Enter 0 if there are none. A blank field or an older snapshot without a breakdown leaves the estimate off. Auto-scan uses the visible loot when the snapshot was taken. The sale bonus never changes stack prices or recorded balances. Toggle **Stack prices → Customize → Labels → Solo sale total (+50%)** and choose **Apply changes** to control both estimates.

In **Net worth**, switch on **Stack prices**, hide the popup and open your Bag in ROB RUN. This works independently of Auto-scan. The overlay places each stack's estimated value above its icon, leaving the quantity and mouse input alone. Use windowed or borderless mode. The overlay hides when the inventory closes, the game loses focus or a macro, recording or calibration runs.

Open a box, safe, nightstand or vehicle trunk beside your Bag. Prices, folded collection corners and gold high-value dots also appear on recognized items in the left-hand six-column grid. RobAFK looks for the English **Bag** heading and the left grid's dividers, so the container can have a different title. Labels follow both grids while they scroll. Scroll to bring an entire item into view and move the cursor away if a tooltip covers it. Other layouts may be skipped. Loot detection is read-only and leaves net worth tracking and automatic deposits limited to the Large Nightstand.

Tab and E trigger a faster check for the Bag heading. Holding E keeps the check active through long interactions. After the Bag appears, the overlay listens for mouse wheel movement to refresh prices faster during scrolling. This does not record or intercept input. The scanner also polls for changes when you use other controls. Tab or Escape hides existing labels on the next key check. A separate heading check can hide labels while an item scan is still running. If a tooltip or a bad frame hides the heading, the labels stay for as long as the same stacks are still in view. Otherwise they hide after a fraction of a second.

During an open inventory session, RobAFK reuses matches for identical panels and icons. The scanner checks the grid position and rarity before reusing an icon and reads the current quantity whenever a panel changes. A cursor can cover part of a slot, or the screen can flash or dim, without hiding its label if most of the icon is unchanged. If the cursor covers the quantity, the last one stays for up to a second and then the label hides until the quantity is clear. A stack that is taken or replaced loses its old label on the next scan, and a quantity that can be read is always used. The exception is a quantity that looks like the end of the last one, such as 13 turning into 3. That can take a second to update, because a cursor over the first digit looks the same. Closing the Bag or switching apps clears these temporary matches.

While labels are visible, RobAFK keeps a temporary copy of the inventory area behind them in memory. If a slot still matches, RobAFK removes its own overlay pixels from the next scan so prices and markers don't interfere with recognition. A visible change to an item or count bypasses this correction for that slot. While scrolling, RobAFK only blends out its own old label there. Hiding the overlay clears the reference. This check saves no screenshots.

![Stack prices on a saved inventory frame](docs/stack-prices.png)

Prices are plain lettering with a dark outline, coloured by rarity. White, green, purple, gold and red indicate Common, Uncommon, Epic, Legendary and Exotic by default. Compact labels use K and M only when the shortened amount is exact. For example, $60,000 becomes $60K and $192,160 stays $192,160. Switch on **Full amounts** in **Stack prices** to show every digit. Press **Ctrl + Shift + H** with ROB RUN focused to temporarily hide or show the overlay.

### Collection items

A **folded cyan corner** with a check mark at the top right means a recognized item can be used in a collection. The [ROB RUN 0.7.4 collection list](https://robrun.kulink.app/wiki/collections/) contains 34 collections with 108 distinct item variants. RobAFK checks eligibility by item ID. It cannot see your turn-in progress. An item can qualify even if you still need more copies.

In **Net worth → Stack prices**, choose **All collections** or a specific collection in the catalog filter. Select an item to see every matching collection and required quantity. For example, Alcohol is required in both Basic Collection 1 and Additional Collection 1. Each asks for 10. To change which corners appear in the game, go to **Customize → Highlights → Collection items**. The catalog filter is independent of your in-game choice.

### Customize the overlay

Choose **Customize** to see an offline preview with your own prices. **Apply changes** saves settings on this PC. **Cancel** leaves the saved style in place.

- **Labels** offers Minimal, Plain ink and Detailed presets. Adjust font size, outline opacity and position. **Per slot** divides the stack total by the number of squares the item occupies, rounded to the nearest dollar. A $29,556 laptop taking two squares displays $14,778/slot.
- **Highlights** can mark valuable items with a gold dot. It is off by default. Set **Gold dot from** to the lowest value per occupied slot that should get one. Set a minimum value to hide low-value prices or turn on a pulse for Exotic items. Both thresholds compare the exact value per slot, even when displaying stack totals. Set either threshold to 0 to disable it. Folded corners remain visible below the minimum and when the count is unclear.
- **Colors** changes each rarity accent independently. Use **Restore rarity colors** to return to the defaults.

[Overlay preview](docs/loot-editor.png) · [Collection filter](docs/collections.png)

Select **Stack prices** to search 512 priced variants by name, category or item ID. Filter by rarity, select an entry and edit its unit price. **Use default** restores that variant. Cash has no fence price. Previously saved overrides and custom items carry over.

The overlay checks both the red slot gradient and the icon for all 23 Exotic entries. Keep the lower corners visible. A cursor or tooltip may hide a price. Calibration references include the [Exotic Lottery Ticket](https://timesaver.gg/blog/rob-run-how-to-make-money-fast) and [BIG EGG #53](https://timesaver.gg/blog/rob-run-cargo-guide). The overlay processes color locally. Net worth and farming still use their original grayscale checks.

The reader expects the standard six-column layout, up to three quantity digits and item sizes from 1×1 to 4×2. It compares compact icon signatures locally. When a capture includes RobAFK’s colour filter, the reader corrects the inventory pixels in its private copy. Rarity comes from the hue of the slot, so small brightness changes don't affect it. Items with the same picture and the same price are read as the one that stacks. The closer two icons are, the clearer a match has to be, and nearly identical ones only get a label if both would show the same one. A progress bar that is not full tells a partly filled item, such as an Action Camera, from the finished one. Close matches, shared icons with different prices, obscured quantities, different HUD scales and external colour adjustments may still cause missing or incorrect readings. Keep the popup clear of the Bag and check important prices against the game.

For a new single-slot item, open your Bag, return to the price list and select **Refresh list**. Pick an unpriced icon and enter the name and value of one item. The app keeps up to 64 custom references in `%LOCALAPPDATA%\RobAFK\stack-prices.json`. Unsaved samples stay in memory.

The offline catalog uses ROB RUN 0.7.4 unit fence values from the [ROB RUN Wiki](https://robrun.kulink.app/wiki/items/), cross-checked against [ROB RUN Status](https://robrunstatus.com/items) and [patch notes](https://robrun.kulink.app/wiki/patches/). Weapon estimates use the individual item pages' fence values. Wear, loaded ammunition and buyer bonuses can change the actual payment. ROB RUN and its item art belong to Kefir. The new matching data contains numerical signatures, without the wiki images.

## Visuals

Open **Visuals** in the Autopilot or Macros header. Colours and crosshairs are off by default. Pick a preset and choose **Apply**, then return to ROB RUN. A dot beside Visuals means at least one option is enabled. **All off** disables both without deleting your saved designs.

The offline preview uses a screenshot from the [official ROB RUN Steam listing](https://store.steampowered.com/app/4262460/ROB_RUN/).

**Colours** offers Original, Competitive, Vivid, Shadows, Warm and Muted. Select **Compare** to see the original scene or **Adjust** to change vibrance, contrast, brightness and warmth. Vibrance controls saturation through a Windows colour matrix. Competitive starts at +40 saturation, +8 contrast, +3 brightness and −4 warmth. These are starting points on RobAFK’s own scale. Select **Original → Apply** to remove the filter alone.

The Windows filter affects **all monitors** while the ROB RUN window has focus. Switching away or exiting RobAFK restores the previous colours. An existing Windows magnification colour filter is left alone.

**Crosshairs** includes 24 presets. Hover over a tile to preview it at actual size in the centre of the screen containing RobAFK. Click to select it. Choosing **New** or **Customise** updates the same on-screen preview as you edit. While the menu is open you can switch to ROB RUN to see the draft over the game. Other apps hide the preview. Leaving Crosshairs or hiding the popup restores the saved setting. Choose **Apply** to keep your selection. Pick a shape and colour, tune the sliders and choose **Save & use**. Tap the zoom button to see the design at 1× or 3×. Zoom only affects the preview. Select a saved design under **Saved** to edit or delete it. Up to 32 custom designs are stored locally in `%LOCALAPPDATA%\RobAFK\visuals.json`, separately from your macros.

The overlay is click-through and centred on the game client. Use windowed or borderless mode. It does not remove any in-game reticle. Both effects pause during macro runs, recording and calibration so they stay out of the way of visual recognition.

[Colours](docs/colours.png) · [Crosshairs](docs/crosshairs.png) · [Editor](docs/crosshair-editor.png)

## Start with a saved room

Click the room name to switch routes. Select **Once**, **Repeat** or **Overnight**. From the starting corner, press **F5** to start. Press it again to pause or resume.

Autopilot looks for three consistent views before it sets off. If the room lacks a progress reference, it observes the first ripe harvest automatically. Leave the game focused and the mouse still. If the progress indicator is unclear, the app pauses. Use **Options → Learn harvest** as a fallback. This is visual recognition, so changes in viewpoint or lighting can still affect results. Watch the first pass.

The active table can show an estimated percentage when the white line beneath **HARVEST** is readable. When the line cannot be resolved, RobAFK can instead follow a sustained progress label. A checkmark requires the indicator to clear and the normal game view to return. If the bar becomes unreadable, a saved Harvest Bag notification can confirm the harvest when it newly appears after the five-second interaction and the prompt turns grey. Otherwise the table stays pending. The popup offers a way to confirm it if you saw the harvest finish.

RobAFK can isolate the label from larger saved calibration images without changing those images. It can also keep both the dim and available appearances of a mapped prompt. A new room-specific progress reference is saved only after a verified harvest or a learning pass.

When the saved calibration includes the Grow Table heading, RobAFK verifies both the heading and the outline around Harvest before pressing E. If Open or Modification is highlighted, select Harvest and resume. Where foreground plants and the wall have shifted by different amounts, four matching landmarks can identify the table while the Harvest row is selected. Similar matches at multiple tables still pause the run.

**Resuming an interrupted trip between tables** is possible with **Options → Auto recovery** enabled. Hold still on your original walk, facing the same direction. RobAFK compares the scene against intermediate views from the saved room. It only rejoins a distinctive stretch of the walk after repeated matches and a final check before moving. Some places, including sharp turns, jumps and repeated scenery, are unsuitable. If it pauses, face Harvest at a mapped table or return to the starting corner. The return walk still checks for unfinished tables and outstanding deposits.

During Autopilot the popup tries to keep the prompts and Bag grid visible. If it overlaps a required area, it can move to another corner until you stop. Dragging it during the run overrides placement. If the game is too small for a clear spot, **F9** hides the popup without stopping the run.

The live strip shows each table in walking order. A white check means harvested, a clock means still growing and an outline marks the current table. The strip stays on screen while paused.

**Once** waits until every table is harvested. **Repeat** lets you choose the interval on the home screen. Go to **Options** to change **Auto deposit** and **Wait for all plants**. **Edit schedule** sets a run count or custom delay.

For a single trip, choose **Once** and switch **Wait for all plants** off under **Options**. RobAFK starts in five seconds, skips unripe plants, deposits when enabled and stops on return. It skips anti-AFK and leaves a trip summary at `%LOCALAPPDATA%\RobAFK\last-trip.log`.

Select **Overnight** and choose a local stop time or a duration of 2, 4, 8 or 12 hours. Choose **Start overnight**. The first pass starts in five seconds. RobAFK waits a full interval after each pass and jumps every two minutes while waiting. The stop time can be up to 16 hours ahead.

RobAFK asks Windows to keep the display and system awake during an overnight run. Pause, stop and exit release that request. Keep the game focused. The session log is at `%LOCALAPPDATA%\RobAFK\overnight.log`. The optional command line `--until=<Unix time in seconds>` starts the selected room with storage enabled when mapped. Add `--next=<Unix time in seconds>` to defer the first pass. If that time falls at or beyond the cutoff, only the idle jumps run.

When a server banner covers the bag, RobAFK waits for the message to clear and checks the slots again. A service outage or a persistent mismatch still pauses the session. If a room has a saved side approach to its starting corner, Auto recovery checks the compass after turning and requires the original starting view before clearing the pass.

If ROB RUN loses focus during an overnight countdown, RobAFK releases its keys and waits. When focus returns, **Auto-resume in** shows the time left until both conditions are met. ROB RUN must stay focused for five seconds and Windows must have five minutes without input. New activity resets the idle countdown. Farming then resumes on its original schedule, with a five-second delay if the scheduled time passed. Manual pauses and interruptions during movement or transfers require a separate resume.

### After an interruption

- **Harvesting** — If you saw the five-second bar finish, choose **Yes, resume** while paused or **Mark harvested** on the room screen. Ordinary Resume leaves that table eligible for another check. Only confirm a harvest you know finished.
- **Depositing** — Leave the nightstand inventory open or face its **Open** prompt. On resume, Autopilot verifies the storage and player Bag titles. It compares the matching harvest slots with the saved layout before continuing. If the selected stack is already gone, it advances past that click. If the original layout remains stable, resuming permits another attempt. The last empty layout is saved before closing the menu.
- **Manual changes** — If you moved items during a pause, stop and use **Options → Rescan bag** to discard the old slot positions. If you already moved every harvest bag, choose **Unloaded manually → Confirm**. Both keep completed tables. **Reset pass** clears all unfinished progress.

Slot tracking uses a six-column, nine-row player Bag and visual icon matches. It checks the player's slots and cannot prove the destination received the items. An unexpected change pauses the run. Full storage or a different game layout may require your attention.

## Auto deposit

On the standard Bag grid, a confirmed transfer requires the selected harvest icon to disappear and the slot to look empty. When an existing inventory calibration includes the Bag heading, ordinary macros can use the same two-heading and slot checks. If a tooltip, popup or other item covers the selected slot, the controller pauses instead of counting the transfer.

In **Macros**, choose a recording that includes a Deposit section. Turn on **Auto deposit** to keep the recorded table inputs while making the deposit visual. Smart farming already includes this behavior. In Autopilot, use the room’s own Auto deposit switch.

RobAFK uses the recorded approach until it sees the nightstand prompt. It releases movement, looks for the calibrated name and Open action on consecutive frames, then presses E. If the approach misses, it looks for the top of the nightstand at several distances and makes short camera or movement adjustments. Search is local, bounded and depends on the cabinet or prompt being near the learned view. It cannot find a container across the map. If matching fails it pauses.

**Deposit now** starts a real transfer after five seconds from your current position near the closed container. It skips the table route and return walk. Keep the mouse still and keep the popup clear of the Bag column. With Auto deposit enabled and Smart farming off, no matching harvest bags means the app closes the inventory without transferring anything. When Smart farming or Autopilot expects a harvest it pauses instead. When a stack is present, RobAFK checks the slot, Ctrl-clicks, moves the pointer off the slot and looks for a stable drop in the stack count. If the count stays unchanged it pauses. Check that the container has free space and Ctrl-click still moves items.

If the storage location or layout changes, update **Settings → Calibration → Container prompt** from a normal view of the closed cabinet. Include its name and the Open text in the selection. The app also takes a crop from the scene above the crosshair for steering. Confirm the Open nightstand, Your Bag grid and Harvest bag icon references. New Autopilot room profiles capture their own approach. Existing macro recordings keep their original deposit actions for use when both visual options are disabled.

## Autopilot

Select **Options → Map another room** for a new layout. Existing recordings remain under **Macros**. Mapping observes the game for up to five minutes. A saved room only sends farming inputs after you explicitly start a run.

### Walk only · plants can still be growing

1. Start in a distinctive corner, wait for the countdown and keep the game visible.
2. Pause at each Grow Table with the Harvest option visible, even when grey. Check that the counter increases. Press **F6** to mark the first table if no reference is available, or to mark a missed table.
3. With **Include storage** on, pause at the closed nightstand's Open prompt. If there is a matching saved storage view, the app can reuse it. Otherwise follow the popup to open storage with **E**, wait one second and close with **Tab**. No deposit is needed while mapping.
4. Return to the original view and stand still for about two seconds to save. **F7** also finishes at the start. **F8** cancels.

### Harvest as you go · when all tables are ready

1. Use your usual game resolution, HUD and mouse sensitivity. The initial layout is based on the 1920 × 1080 Grow Room, Bag and Large Nightstand interface. Start with ripe tables and enough bag space. Keep the game visible and close chat and menus.
2. Choose a distinctive starting view with fixed objects on both sides. Name the room and select whether to include storage. Start learning and let the three-second countdown finish before moving.
3. Visit one to six tables in order. Stand still briefly at each bright **Harvest** prompt, press **E**, and let the five-second bar finish without turning the camera. Avoid unrelated interactions. No per-table markers are needed.
4. If including storage, face the nightstand and open it with **E**. Wait one second, transfer only harvest bags, wait another second and close with **Tab**. The learner uses the existing bag icon or looks for at least two identical stacks transferred into storage.
5. Walk back to the exact starting view. Wait for **Start matched** and press **F7**. If the angle is off, adjust while still learning. **F8** cancels. A failed learning pass leaves your previous rooms and macros in place.
6. Wait until the plants are ready again. Select **Start farming** from the learned position. New profiles default to a single completed pass, a five-second delay and a 30-minute interval. Select **Harvest interval** to change them. **F5** starts, pauses or resumes the selected mode. **F8** stops and **F9** toggles the popup.

### How it recovers

The learned approach provides movement and camera input between visual checkpoints. Autopilot compares groups of scenery features, corrects moderate camera offsets, checks prompts, and watches for harvest progress to finish. Walking runs on its own clock while a separate worker checks the game view. Late observations are discarded. With recovery enabled, RobAFK can back up when blocked, probe nearby positions and retry interrupted interactions. If a different mapped table is clearly visible for three consecutive checks, Autopilot can update its position twice per trip. Identical scenery, large changes in angle or lighting, and unexpected menus can still defeat recognition. Ambiguous or repeatedly missed checkpoints pause the run.

Completed tables are recorded locally. After an interruption, face a mapped table or reset to the learned starting view and resume. The route passes completed tables without harvesting them again. When a prompt stays grey, the first recheck is due in two minutes. Consecutive trips without a harvest increase the wait to four and then eight minutes, capped at the chosen interval. Collecting a table resets the wait. Anti-AFK keeps its own timer during these rechecks. **Options → Reset pass** clears unfinished progress if you harvest the remaining tables manually. With Auto deposit on, the app checks Bag capacity between tables using Tab. When fewer than six slots look empty it follows the rest of the learned path to storage, deposits, returns home and revisits unfinished tables. Only visually matching stacks in the Bag grid are targeted. Check the first pass under supervision. A transfer that cannot be confirmed or a full container pauses the run and requests a Windows notification.

Profiles, cropped visual references and partial progress are stored in `%LOCALAPPDATA%\RobAFK\Rooms`. Failure screenshots may include chat or overlays and stay under `%LOCALAPPDATA%\RobAFK\Vision\Failures`. Relocated furniture, a different HUD or a changed game layout may require a new walkthrough. Autopilot does not claim to know exact world coordinates.

## Record a macro

1. Open ROB RUN. Stand where every run should start, looking at the first table. Borderless windowed mode makes it easier to see the popup.
2. Choose **Record new**, name the route, enter a starting landmark and select 1–6 tables. Enable mouse movement if the route needs camera turns. With it off, clicks still happen at the current pointer location.
3. Choose **Start recording**. Focus the game if requested. The three-second countdown begins when the game has focus. Keep chat closed. Recording captures supported gameplay keys and mouse input while the game is in front.
4. Finish a whole table, then press **F6** before walking to the next one. If you enabled **Deposit before return**, press F6 after the last table, walk to the container, open it with E, deposit, close it and press F6 again. Walk back to the starting spot, restore the camera angle and press **F7** to review.
5. Select a table number or **Return**. Click any step to change its key, duration, position or overlap. **Re-record** replaces just the selected section. **Save route** stores the changes. The room name opens saved routes. In the editor, **Route details** lets you rename a route or change its recording options.
6. Use **Test once** from the editor while lined up at the start. Check that it collects the plants and returns to the same spot. Test several passes before leaving it running.

## Smart farming

Choose a route from the title. For a single long recording, open **Edit → Auto-split**. Review the numbered sections, Deposit and Return. **Save route** makes a separate copy. Auto-split groups E presses separated by at least 2.2 seconds and recognizes an E/G/Tab deposit. It checks that the resulting raw event sequence is unchanged. If the suggested boundaries are wrong, use **Move to…** on individual steps or **Re-record** the affected section.

1. Open **Settings → Calibration**. Use **Capture both harvest views** to get the two harvest samples in one pass. Press **F6** when the ready prompt is visible, harvest manually, then press **F7** midway through the bar. The popup returns for you to select and save each reference. Drag a tight rectangle around the requested feature and check the enlarged preview. For individual samples, select **Set** or **Replace**, switch to the game and press F7. **Test** checks one reference without sending input. F8 cancels capture. Only the selected crop or grid coordinates are saved by the wizard.
2. Under **Smart farming**, turn it on and choose how many corrections to try. Movement is in milliseconds. Camera correction is relative mouse counts. Zero disables that correction. Missed probes are reversed before trying another direction. Corrections cannot guarantee the position when walls or other players interfere.
3. **Edit → Test section** begins from the location where that section's walk begins. It performs real actions. A full test verifies the starting view and the return view. Select a one-run limit for the first scheduled check. Keep the game visible, with chat and unrelated menus closed.
4. **F8** stops everything. A failed checkpoint pauses the route. Review the failure text and the image under **Settings → Failure images**, if enabled. Resume restarts the route from the beginning. Reset your position first. If earlier tables are still growing, wait until they're ready.

### What the checks mean

| Reference | What to capture |
| --- | --- |
| Start landmark | Fixed details at the start, such as the framed plan on the left. Keep the camera consistent. |
| Gameplay HUD | A stable label, such as SHIPMENTS. |
| Ready to harvest | The bright Harvest text on the selected Grow Table. A dim label should fail the check. |
| Harvest in progress | A stable title visible throughout the bar, excluding the moving fill. |
| Container prompt | The name and Open prompt on the correct container. |
| Open nightstand | The unique title in the open storage window. |
| Harvest bag icon | A tight crop of a single bag, excluding the quantity. |
| Your Bag grid | Only your visible inventory slots. Exclude the container, equipment and pouch. |

The last four references are needed only for routes with a Deposit section. Keep the game at the calibrated resolution and HUD scale. Recalibrate after moving furniture, changing resolution or changing the UI. The app reads the visible game area, so keep overlays and other windows away from the selected regions. References are shared between routes on this PC.

Smart farming uses recorded approaches, then replaces the first E and the rest of each table section with a visual interaction. It expects one harvest per table. It checks for a bright prompt, confirms the progress indicator and waits for it to disappear after about five seconds. A greyed-out prompt, early interruption, failure to find a target or a mismatched return pauses the run. The counter is based on the progress indicator, not a server confirmation. A matching prompt alone cannot identify which identical table is in front of you.

In Deposit it uses the approach up to E, then looks for the calibrated open nightstand. It Ctrl-clicks matching icons **only inside the selected Bag grid**. It checks that the visible count drops before continuing, then closes with Tab. Recorded G sweeps and inventory clicks are ignored in this mode. If a transfer cannot be confirmed, it pauses. Keep the mouse still. Matching is visual, so closely similar items may be confused. Test under supervision before relying on it.

## Run a schedule

**Start after** controls the first run. Use **5 seconds** to get started now, **One interval** to wait a complete growth cycle or **Custom** for a separate first delay. **Repeat every** measures time between scheduled starts. A 3m 24s route on a 30-minute schedule leaves 26m 36s between finishing and the next start. Missed starts are skipped. Select **No run limit** to choose how many runs to allow. Zero means unlimited.

Enable **Anti-AFK jump** for one jump every two minutes while waiting. It is suspended during harvesting, recording and tests. Select **Jump only** in Settings to run just this timer. The default jump key is Space.

| Default | Action |
| --- | --- |
| F5 | Start the selected route from the home screen, pause or resume |
| F6 | Mark the next section while recording |
| F7 | Finish recording and review |
| F8 | Stop all running actions, or end recording for review |
| F9 | Show or hide the popup |

Change keys under **Settings**. Choose distinct F1–F11 keys. If a shortcut is already in use, choose a different one. The app needs the emergency shortcut available before starting.

## Focus and timing

RobAFK targets the Windows process named `ROB RUN`. Switching to another application interrupts recording or pauses the schedule. If playback is interrupted, line up at the starting position before resuming. The route restarts from the beginning after a countdown. Stop with F8 before opening chat, menus or switching activities inside the game.

With Smart farming off, playback follows the recorded inputs without checking game state. Both modes depend on camera sensitivity, frame rate and game response.

## Local files and development

Routes and preferences are saved in `%LOCALAPPDATA%\RobAFK\routes.json`. The previous save is retained as `routes.json.bak`. To restore it, exit RobAFK from the tray, keep a copy of the current file and copy the backup to `routes.json`.

Calibration templates are stored in `%LOCALAPPDATA%\RobAFK\Vision`. Optional failure images include the visible game area and may contain chat or overlays. They stay in the local Failures folder until you remove them.

Build on Windows x64 with the .NET 10 SDK specified in `global.json`. The interface is embedded in the executable. The native Windows host uses WebView2, OpenCvSharp, Windows Raw Input and SendInput.

The app and tests each have a NuGet lockfile. Intentional package or SDK changes
can affect the SDK-provided linker as well as WebView2 and OpenCvSharp. Run
`dotnet restore Tests/RobAFK.Tests.csproj --force-evaluate` after an update,
review both lockfile diffs, then verify the locked restore and replay tests.

```powershell
dotnet restore Tests/RobAFK.Tests.csproj --locked-mode
dotnet publish App -c Release -r win-x64 --self-contained true --no-restore -o Release
dotnet run --project Tests -c Release --no-restore
dotnet run --project Tests -c Release -- --built-in
dotnet run --project Tests -c Release -- --displays
dotnet run --project Tests -c Release -- --scaled
dotnet run --project Tests -c Release -- --window
.\Release\RobAFK.exe --check
```

For a quiet native check, use `dotnet run --project Tests -c Release -- --popup-only`.
This exercises the hidden WebView2 popup with a temporary profile and simulated
game input. It skips the visible overlay checks and preview captures. Run
`--window` separately when checking desktop overlays.

The built-in test replays growing and ripe tables using synthetic frames, embedded references and a temporary profile. The window test uses simulated game input, a hidden popup with software rendering, and its own temporary library. Add `--no-previews` to skip capturing the test popup. The packaged check exits with code 0 once the embedded popup initializes. It does not start a macro.
