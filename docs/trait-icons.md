# Human trait icons

The three sheets use transparent 24 × 24 cells in four rows of four. Each cell has at least one clear pixel along every edge. The bit position of each [trait](../agents/humans/HumanTraits.cs) selects a cell, starting at zero in the top left and reading across. The profile, catalog and family tree share this order.

| Slots 0–15 | Slots 16–31 | Slots 32–47 |
| --- | --- | --- |
| ![Big Guy through Lazy](../assets/ui/hud/traits_1_4x4.svg) | ![Adventurous through Catnapper](../assets/ui/hud/traits_2_4x4.svg) | ![Team Player through Late Bloomer](../assets/ui/hud/traits_3_4x4.svg) |

The built-in GPT Images tool generated the three source sheets. The second sheet served as a style reference for the third. Each sprite was fitted to its cell, sampled on the pixel grid and mapped to a shared palette. The final SVGs use solid paths with small pixel corrections for details such as the rabbit's face and the healing cross.

## Sprite order and roll chances

Each entry names the trait and the attributes that favor it on a [fresh roll](../README.md#named-trait-rolls). Multiple scores are averaged. “Low” uses 100 minus the score. Lucky always rolls at 3%.

| Sheet | Row | Left | Center left | Center right | Right |
| --- | --- | --- | --- | --- | --- |
| 1 | 1 | **Big Guy** · Strength, Vitality | **Tiny** · Low Strength | **Lightning Fast** · Dexterity, Endurance | **Sluggish** · Low Dexterity |
| 1 | 2 | **Iron Body** · Vitality, Endurance | **Frail** · Low Vitality | **Tireless** · Endurance | **Glutton** · Strength |
| 1 | 3 | **Small Appetite** · Endurance | **Regenerative** · Vitality | **Brave** · Courage | **Coward** · Low Courage |
| 1 | 4 | **Kindhearted** · Empathy, Generosity | **Greedy** · Low Generosity | **Workaholic** · Diligence | **Lazy** · Low Diligence |
| 2 | 1 | **Adventurous** · Curiosity | **Homebody** · Low Curiosity | **Genius** · Intelligence, Recall | **Natural Leader** · Sociability, Intelligence, Courage |
| 2 | 2 | **Green Thumb** · Diligence, Dexterity | **Beast Friend** · Empathy, Courage | **Long-Lived** · Vitality | **Lucky** · Fixed |
| 2 | 3 | **Second Chance** · Vitality, Courage | **Mentor** · Intelligence, Generosity | **Storyteller** · Sociability, Empathy | **Seed Saver** · Diligence, Recall |
| 2 | 4 | **Rainmaker** · Dexterity, Intelligence | **Berry Nose** · Curiosity, Recall | **Pack Rat** · Strength, Endurance | **Catnapper** · Endurance |
| 3 | 1 | **Team Player** · Sociability | **Lone Wolf** · Low Sociability | **Living Map** · Recall, Generosity | **Scatterbrain** · Low Recall |
| 3 | 2 | **Woodworker** · Strength, Dexterity | **Prospector** · Curiosity, Diligence | **Master Builder** · Strength, Intelligence | **Quartermaster** · Generosity, Diligence |
| 3 | 3 | **Herbalist** · Empathy, Intelligence | **Tracker** · Courage, Recall | **Deep Sleeper** · Vitality | **Camper** · Curiosity, Endurance |
| 3 | 4 | **Outgoing** · Sociability | **Reserved** · Low Sociability | **Quick Study** · Intelligence, Curiosity | **Late Bloomer** · Diligence, Endurance |

## Shared prompt

Use case: stylized-concept. Create a square 4-column by 4-row pixel art icon sprite sheet for a cozy medieval village simulation RPG. EXACTLY 16 distinct isolated objects on full transparent background. Equally spaced invisible 4 by 4 grid with centers at 12.5%,37.5%,62.5%,87.5% both ways. Each icon is a simple bold silhouette drawn on a chunky 20x20 logical pixel grid within a 24x24 cell. Equal size and generous clear space between icons. Classic 16-bit hand-pixeled inventory sprites, blackened navy chunky stair-step outlines, flat jewel colors with one bright highlight and one deep shadow, limited palette of gold, mint green, vermilion, cornflower blue, violet, ivory and brown. Very low resolution, crisp big square pixels. Readable at tiny size. No text, letters, labels, borders, tiles, backgrounds, glow or drop shadows. Order left to right.

## Sheet 1

Row 1: large flexed muscular arm, tiny brown mouse, golden lightning bolt, slow snail with spiral shell.
Row 2: riveted silver breastplate, cracked bone, winged golden boot, big roast chicken drumstick.
Row 3: single small red apple with bite missing, red heart with white plus sign, roaring golden lion head, scared white rabbit with raised ears.
Row 4: open hand offering a pink heart, bulging gold coin purse, steel hammer with bright sparks, soft violet pillow.

## Sheet 2

Row 1: round brass compass with red needle, cozy cottage with red roof, bright yellow lightbulb, three-point golden crown with a red jewel.
Row 2: green seedling in soil, brown paw print with pink pads, golden hourglass, green four-leaf clover.
Row 3: fiery orange phoenix with wings spread, open blue book with a gold star, wooden lute, brown sack spilling wheat seeds.
Row 4: blue rain cloud with three blue drops, bunch of red berries with green leaves, stuffed brown leather backpack, sleeping orange cat curled up.

## Sheet 3

Row 1: two hands clasped in a handshake, gray howling wolf head, unfolded treasure map with a dotted trail, pink brain with little sparks.
Row 2: bundle of two cut timber logs, cluster of blue-gray rocks with golden glints, red brick wall with a trowel, wicker basket filled with bread.
Row 3: green herbal leaves in a mortar with pestle, two muddy animal tracks, wooden bed with blue quilt, orange camping tent.
Row 4: smiling bright sun face with rays, shy violet snail shell without a snail, a golden shooting star trailing sparks, blooming pink lotus flower.
Match the reference sheet's pixel size, grid, simple outlines and colors exactly. Replace all 16 icons with the new list above.
