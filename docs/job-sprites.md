# Village work sprites

[Open the animated SVG preview](./job-art/village-work.svg) in a browser to see all eight clips together.

The game reads each sheet in row order. Each 4 × 4 grid contains 16 animation frames. Human and cow cells are 24 × 24 pixels. Hen cells are 16 × 16 pixels. Each SVG uses solid rectangles on a transparent background.

| Action | Sprite sheets |
| --- | --- |
| Lift a basket or set it down | [Woman](../assets/humans/adults/female/human_female_basket_4x4.svg) · [Man](../assets/humans/adults/male/human_male_basket_4x4.svg) |
| Treat wounds | [Woman](../assets/humans/adults/female/human_female_treat_4x4.svg) · [Man](../assets/humans/adults/male/human_male_treat_4x4.svg) |
| Milk a cow | [Woman](../assets/humans/adults/female/human_female_milk_4x4.svg) · [Man](../assets/humans/adults/male/human_male_milk_4x4.svg) |
| Pasture production | [Cow](../assets/animals/cow/animal_cow_produce_4x4.svg) · [Hen](../assets/animals/chicken/animal_chicken_produce_4x4.svg) |

The human renderer follows work progress, reversing the basket lift for deliveries. The animal renderer plays each production cycle at eight frames per simulation second. Repeated poses hold key moments.

## Artwork sources

The built-in GPT Images tool generated the key poses. The first reference combined the first four frames of the adult give animations and the cow and chicken idle animations. The second generation used the first result as its reference. The final sheets use pixel-grid sampling, palette matching and manual cleanup of small details such as the basket, bandage and pail.

### First prompt

Create one 4-column by 4-row pixel-art sprite keyframe atlas on a transparent background for a village simulation game. Match the supplied reference atlas extremely closely: same square grid, same exact simple chunky pixel resolution, right-facing side profiles, colors, tiny eyes, blocky flat near-black one-pixel outlines, NO extra detail. Each cell is a 24x24 logical pixel square. Exactly sixteen separate figures. No floor, no shadows, no lines or captions. Row 1 is the same brown-haired bearded man in green in every column, row 2 the same red-haired woman in teal in every column, both standing facing RIGHT. In columns 1 and 2 both people are provisioners, first reaching down to a little golden woven basket of round white eggs at knee level, then lifting that same basket in both hands to chest level. In columns 3 and 4 both people are medics, first holding a little brown leather medicine bag marked with a white plus sign at their waist, then extending a white rolled bandage in front of them with the bag still at their waist. Keep the feet in the same place. Row 3 is the reference black and white cow, facing right, with pink nose and udder, reacting to milking: vary head tilt, blink, swish tail upward, lower head in four key poses. Row 4 is the reference white hen with red comb and yellow beak facing right in 4 egg-laying poses: standing, squat low, wings lifted and crouched, standing up with a single ivory egg behind her on the left. Keep all rows evenly spaced. Use simple square pixels with the exact proportions from the reference.

### Second prompt

A square 4 by 4 animation keyframe sheet of sixteen isolated pixel art figures on full transparency. Exact same two human villagers as reference. There are no animals in this new sheet. Keep horizontal and vertical cell centers equally spaced. Same simple chunky pixel grid, right-facing profile, flat color, one pixel dark outline, each cell 24x24 logical pixels, short thick arms, same face and palette. First row brown haired bearded man in green. Second row red ponytail woman in teal. For these first two rows, fill in missing in-between animation frames: first column holding the reference golden wicker egg basket in both hands at thigh height, second column lifting it higher to belly height, third column holding the same small brown leather medicinal satchel with white plus and taking out a white bandage roll, fourth column reaching with bandage to the right and satchel at hip. Third row same man, fourth row same woman. For these two bottom rows make a 4 pose sequence of dairy work: holding small grey metal milk pail on ground on right, bending down lifting pail up to knee, lifting it to hip, then showing off the pail full of fresh white milk in front of chest. Feet grounded consistently in each cell. No text, markers, lines, shadow or scenery. Be faithful to the models, clothes, silhouette, very simple blocky geometry in attached game sprite sheet.
