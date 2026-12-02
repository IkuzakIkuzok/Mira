"""Package the source artwork as a multi-resolution Windows icon.

Run with Python and Pillow: python tools/build_icon.py
Neither is required to build or run Mira; the generated ICO is checked in.
"""

from pathlib import Path

from PIL import Image


ASSETS = Path(__file__).resolve().parents[1] / "Mira" / "Assets"
SIZES = (16, 20, 24, 32, 40, 48, 64, 96, 128, 256)


def main():
    with Image.open(ASSETS / "Mira.png") as source:
        artwork = source.convert("RGBA")
        if artwork.width != artwork.height:
            raise ValueError("Icon artwork must be square.")
        artwork.save(ASSETS / "Mira.ico", format="ICO", sizes=[(size, size) for size in SIZES])
    with Image.open(ASSETS / "Mira.ico") as icon:
        if icon.ico.sizes() != {(size, size) for size in SIZES}:
            raise ValueError("The icon is missing one or more required sizes.")
    print(f"Created {ASSETS / 'Mira.ico'} with {len(SIZES)} sizes.")


if __name__ == "__main__":
    main()
