"""Extract ordered RGBA frames from Qt resource animation packages."""

import argparse
import io
import xml.etree.ElementTree as ET
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter
from PyQt5.QtCore import QFile, QIODevice, QResource


RESOURCE_ROOT = "/chomik-extract"
SOURCE_FRAME_DELAY = 40
PREVIEW_FRAME_DELAY = 60


def read_resource(name):
    resource = QFile(f":{RESOURCE_ROOT}/{name}")
    if not resource.open(QIODevice.ReadOnly):
        raise FileNotFoundError(name)
    try:
        return bytes(resource.readAll())
    finally:
        resource.close()


def decode_frame(name):
    with Image.open(io.BytesIO(read_resource(f"jpeg/{name}.p.jpg"))) as color:
        premultiplied = np.asarray(color.convert("RGB"), dtype=np.float32)
    with Image.open(io.BytesIO(read_resource(f"jpeg/{name}.a.jpg"))) as mask:
        alpha = np.asarray(mask.convert("L"), dtype=np.uint8)

    if premultiplied.shape[:2] != alpha.shape:
        raise ValueError(f"{name}: color and mask dimensions differ")

    # The color JPEG was composited against black. Restore straight RGB
    # before using the grayscale mask as the PNG alpha channel.
    divisor = np.maximum(alpha, 1).astype(np.float32)[..., None]
    rgb = np.clip(np.rint(premultiplied * 255 / divisor), 0, 255).astype(np.uint8)

    # Suppress JPEG ringing and disconnected faint specks while retaining edge
    # antialiasing and the semi-transparent shadow near the character.
    clean_alpha = alpha.copy()
    near_visible = np.asarray(Image.fromarray(alpha).filter(ImageFilter.MaxFilter(7))) >= 32
    clean_alpha[(alpha <= 8) | ((alpha < 32) & ~near_visible)] = 0
    clean_alpha[alpha >= 247] = 255
    rgb[clean_alpha == 0] = 0
    return Image.fromarray(np.dstack((rgb, clean_alpha)))


def save_preview(frame_paths, destination):
    previews = []
    for path in frame_paths:
        with Image.open(path) as frame:
            frame = frame.convert("RGBA")
            background = Image.new("RGBA", frame.size, "#e3e6ed")
            background.alpha_composite(frame)
            previews.append(background.convert("RGB"))
    previews[0].save(
        destination,
        save_all=True,
        append_images=previews[1:],
        duration=PREVIEW_FRAME_DELAY,
        loop=0,
        disposal=2,
        optimize=False,
    )


def extract(source, output_root):
    source = source.resolve()
    if not QResource.registerResource(str(source), RESOURCE_ROOT):
        raise ValueError(f"Cannot open Qt resource package: {source}")

    try:
        xml = read_resource(f"{source.stem}.xml")
        root = ET.fromstring(xml)
        output = output_root / source.stem
        output.mkdir(parents=True, exist_ok=True)
        (output / f"{source.stem}.xml").write_bytes(xml)

        config_lines = []
        extracted = set()
        for animation in root.findall(".//animation"):
            original_name = animation.attrib["name"]
            name = original_name.split("_", 1)[0]
            frames = [entry.text.strip() for entry in animation.findall("file") if entry.text]
            if not frames:
                continue

            frame_paths = []
            config_lines.extend((name, str(len(frames))))
            for frame in frames:
                path = output / f"{frame}.png"
                if frame not in extracted:
                    decode_frame(frame).save(path)
                    extracted.add(frame)
                frame_paths.append(path)
                config_lines.append(f"{path.name} {SOURCE_FRAME_DELAY}")

            config_lines.append("")
            save_preview(frame_paths, output / f"{name}.gif")
            print(f"{original_name}: {len(frames)} frames")

        if not config_lines:
            raise ValueError(f"No animation frames in {source.name}")
        (output / "anims.cfg").write_text("\n".join(config_lines), encoding="utf-8")
        print(f"Saved {len(extracted)} RGBA frames in {output}")
    finally:
        QResource.unregisterResource(str(source), RESOURCE_ROOT)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sources", nargs="+", type=Path, help="Qt .anim files")
    parser.add_argument("--output", type=Path, default=Path("extracted_animations"))
    args = parser.parse_args()
    for source in args.sources:
        extract(source, args.output)


if __name__ == "__main__":
    main()
