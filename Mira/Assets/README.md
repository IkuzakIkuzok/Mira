# Mira icon

The bright four-point star refers to Mira, the variable star in Cetus. A single
turquoise wave ends in a whale's tail, giving Cetus a recognizable silhouette
while also suggesting changing brightness and the application's waveform
analysis. The midnight-blue tile, ivory star and broad wave keep the mark clear
on light and dark desktops. The star remains the dominant shape at small sizes;
the tail adds detail without introducing fine constellation lines or lettering.

- `Mira.png`: final full-resolution RGBA artwork with transparent corners.
- `Mira.ico`: Windows icon containing 16, 20, 24, 32, 40, 48, 64, 96, 128 and
  256 pixel images, used by both the executable and the main window.

The ICO is embedded in the assembly, so installation does not require loose
image files. To regenerate it from the PNG, install Python and Pillow and run
`python tools/build_icon.py` from the repository root. These tools are only
needed when changing the artwork.

## Generation

Created and refined using the built-in image generation tool, with transparency
enabled. The refinement adds a whale-tail silhouette to the original wave.
The final generated artwork is retained without manual content edits; ICO
packaging only resizes it for Windows display sizes. Both versions were compared
at native icon sizes on light and dark backgrounds before adopting the revision.

### Original prompt

Use case: logo-brand. Create one finished Windows desktop application icon for
Mira, a scientific waveform and spectral analysis tool named after the variable
star Mira in the constellation Cetus. Asset type: a single square application
icon, no presentation sheet, no text. Design a precise, polished, highly legible
emblem: a deep midnight navy rounded-square tile, with a large luminous warm
ivory FOUR-point star occupying the upper center, and a single broad clean
turquoise curved light-wave below it. The undulating curve subtly evokes both
variable stellar brightness and Cetus's ocean association, but should remain an
abstract simple wave, not an animal illustration. Composition: icon fills about
90 percent of the square canvas; transparent outside rounded tile corners.
Star is a solid bold shape with elegantly curved concave sides, a dominant
vertical axis, and enough filled area to remain legible at 16 pixels. Wave is one
smooth thick continuous stroke, with rounded ends, spanning most of the lower
half, with one gentle crest and trough. Keep a clear gap between star and wave.
Premium restrained scientific instrument identity, flat crisp vector-like edges
with only a very subtle tonal navy background gradient. Strong warm-white-on-navy
and turquoise-on-navy contrast, generous balanced spacing, instantly recognizable
silhouette. No tiny sparkles, no constellation dots, no thin orbit lines, no whale
anatomy, no lettering, no border strokes, no photorealism, no texture, no glow,
no 3D, no mockup. This must work as an actual Windows icon at 16, 24, 32, 48 and
256 pixels.

### Cetus refinement prompt

Edit the attached Mira application icon. Keep the existing deep midnight navy
rounded-square tile, transparent outer corners, warm ivory four-point star,
overall layout and high-contrast palette unchanged. Make only one deliberate
design change: transform the RIGHT endpoint of the turquoise wave into a compact,
recognizable whale tail fluke, to refer more directly to Cetus, the Whale
constellation. The wave remains a single clean smooth curve underneath the star,
but its right end rises into a short broad tail stalk topped by two simple filled
sweeping flukes with a clear central V-shaped notch. The tail should be an elegant
minimal silhouette, about one quarter of the tile width, large and solid enough
to remain recognizable at 24–32 px. Keep the turquoise wave-and-tail as one
continuous shape. Give the tail generous navy negative space and keep it clearly
separate from the star. The star must remain the largest and brightest element,
with unchanged placement and proportions. Preserve the simple premium
scientific-tool style and sharp edges; no whale face, no eyes, no full body, no
extra stars, no constellation linework, no lettering, no textures, no glow, no
extra borders or decoration. Maintain a balanced composition and legibility at
16 px. Output just the single finished icon with genuine transparency outside
the tile.
