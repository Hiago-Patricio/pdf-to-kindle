import math
import os
from typing import List, Optional, Tuple

from PIL import Image, ImageDraw, ImageFont, ImageOps

# Compatibility for Pillow 9 vs 10+
RESAMPLE_LANCZOS = getattr(Image, "Resampling", Image).LANCZOS


def _find_serif_font(bold: bool = False, italic: bool = False) -> Optional[str]:
    """Locate a crisp serif TTF font across Linux, macOS, and Windows."""
    if bold:
        candidates = [
            "/usr/share/fonts/truetype/dejavu/DejaVuSerif-Bold.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSerif-Bold.ttf",
            "/usr/share/fonts/truetype/liberation2/LiberationSerif-Bold.ttf",
            "/usr/share/fonts/TTF/DejaVuSerif-Bold.ttf",
            "/usr/share/fonts/dejavu-serif-fonts/DejaVuSerif-Bold.ttf",
            "/usr/share/fonts/liberation-serif/LiberationSerif-Bold.ttf",
            "/usr/share/fonts/noto/NotoSerif-Bold.ttf",
            "/usr/share/fonts/truetype/noto/NotoSerif-Bold.ttf",
            "/System/Library/Fonts/Supplemental/Georgia Bold.ttf",
            r"C:\Windows\Fonts\georgiab.ttf",
            r"C:\Windows\Fonts\timesbd.ttf",
        ]
    elif italic:
        candidates = [
            "/usr/share/fonts/truetype/dejavu/DejaVuSerif-Italic.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSerif-Italic.ttf",
            "/usr/share/fonts/truetype/liberation2/LiberationSerif-Italic.ttf",
            "/usr/share/fonts/TTF/DejaVuSerif-Italic.ttf",
            "/usr/share/fonts/dejavu-serif-fonts/DejaVuSerif-Italic.ttf",
            "/usr/share/fonts/noto/NotoSerif-Italic.ttf",
            "/System/Library/Fonts/Supplemental/Georgia Italic.ttf",
            r"C:\Windows\Fonts\georgiai.ttf",
            r"C:\Windows\Fonts\timesi.ttf",
        ]
    else:
        candidates = [
            "/usr/share/fonts/truetype/dejavu/DejaVuSerif.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSerif-Regular.ttf",
            "/usr/share/fonts/truetype/liberation2/LiberationSerif-Regular.ttf",
            "/usr/share/fonts/TTF/DejaVuSerif.ttf",
            "/usr/share/fonts/dejavu-serif-fonts/DejaVuSerif.ttf",
            "/usr/share/fonts/liberation-serif/LiberationSerif-Regular.ttf",
            "/usr/share/fonts/noto/NotoSerif-Regular.ttf",
            "/usr/share/fonts/truetype/noto/NotoSerif-Regular.ttf",
            "/System/Library/Fonts/Supplemental/Georgia.ttf",
            r"C:\Windows\Fonts\georgia.ttf",
            r"C:\Windows\Fonts\times.ttf",
        ]
    for path in candidates:
        if os.path.isfile(path):
            return path
    return None


def _load_font(size_px: int, bold: bool = False, italic: bool = False) -> ImageFont.FreeTypeFont:
    path = _find_serif_font(bold=bold, italic=italic) or _find_serif_font(bold=False, italic=False)
    if path:
        try:
            return ImageFont.truetype(path, size=max(12, int(size_px)))
        except Exception:
            pass
    return ImageFont.load_default()


def apply_eink_grayscale_contrast(img: Image.Image, strong_paper_whiten: bool = False) -> Image.Image:
    """Convert to crisp grayscale with percentile contrast stretch & gentle gamma for e-ink."""
    gray = img.convert("L")
    hist = gray.histogram()
    total = gray.width * gray.height
    low_target = int(total * (0.015 if strong_paper_whiten else 0.01))
    high_target = int(total * (0.90 if strong_paper_whiten else 0.985))

    acc = 0
    lo = 0
    for v, c in enumerate(hist):
        acc += c
        if acc >= low_target:
            lo = v
            break

    acc = 0
    hi = 255
    for v, c in enumerate(hist):
        acc += c
        if acc >= high_target:
            hi = v
            break

    if hi <= lo + 25:
        lo, hi = 0, 255

    span = float(hi - lo)
    gamma = 1.15 if strong_paper_whiten else 1.05
    lut = []
    for v in range(256):
        n = max(0.0, min(1.0, (v - lo) / span))
        lut.append(int(round((n ** gamma) * 255.0)))

    enhanced = gray.point(lut)
    return enhanced.convert("RGB")


def save_jpeg(img: Image.Image, out_path: str, quality: int = 86) -> None:
    q = max(40, min(98, int(quality)))
    rgb = img.convert("RGB") if img.mode != "RGB" else img
    rgb.save(out_path, format="JPEG", quality=q, optimize=True, progressive=True)


def optimize_image(src_path: str, dst_path: str, quality: int = 86, max_dim: int = 1400, grayscale_eink: bool = False) -> Tuple[int, int]:
    with Image.open(src_path) as raw:
        # Composite alpha onto white if needed
        if raw.mode in ("RGBA", "LA") or (raw.mode == "P" and "transparency" in raw.info):
            rgba = raw.convert("RGBA")
            bg = Image.new("RGB", rgba.size, (255, 255, 255))
            bg.paste(rgba, mask=rgba.split()[3])
            img = bg
        else:
            img = raw.convert("RGB")

        w, h = img.size
        if max_dim > 0 and (w > max_dim or h > max_dim):
            scale = min(max_dim / float(w), max_dim / float(h))
            w = max(1, int(round(w * scale)))
            h = max(1, int(round(h * scale)))
            img = img.resize((w, h), RESAMPLE_LANCZOS)

        if grayscale_eink:
            img = apply_eink_grayscale_contrast(img, strong_paper_whiten=False)

        save_jpeg(img, dst_path, quality)
        return img.size


def rotate_90(src_path: str, dst_path: str, quality: int = 88) -> None:
    with Image.open(src_path) as img:
        rot = img.convert("RGB").rotate(-90, expand=True)
        save_jpeg(rot, dst_path, quality)


def auto_crop_white_margins(img: Image.Image, allow_skip_blank: bool = True, pad_percent: float = 0.025) -> Optional[Image.Image]:
    """Crop excess white margins from rendered scanned/comic pages; returns None if blank."""
    gray = img.convert("L")
    w, h = gray.size
    # Threshold: ink = 255 where pixel < 240, else 0
    mask = gray.point(lambda p: 255 if p < 240 else 0)
    bbox = mask.getbbox()
    if bbox is None:
        return None if allow_skip_blank else img.copy()

    # Check total ink ratio using downscaled histogram to ignore tiny 1-2px dust specks
    small = mask.resize((max(1, w // 4), max(1, h // 4)))
    ink_px = sum(1 for px in small.getdata() if px > 0)
    if allow_skip_blank and ink_px < (small.width * small.height) * 0.0008:
        return None

    # Refine bounding box ignoring stray 1-pixel edge noise by scanning rows/cols on 1/2 scale
    sw, sh = max(1, w // 2), max(1, h // 2)
    half = mask.resize((sw, sh))
    data = list(half.getdata())
    min_row_px = max(2, int(sw * 0.002))
    min_col_px = max(2, int(sh * 0.002))

    row_counts = [0] * sh
    col_counts = [0] * sw
    for y in range(sh):
        off = y * sw
        rc = 0
        for x in range(sw):
            if data[off + x] > 0:
                rc += 1
                col_counts[x] += 1
        row_counts[y] = rc

    top = 0
    while top < sh and row_counts[top] < min_row_px:
        top += 1
    bot = sh - 1
    while bot > top and row_counts[bot] < min_row_px:
        bot -= 1
    left = 0
    while left < sw and col_counts[left] < min_col_px:
        left += 1
    right = sw - 1
    while right > left and col_counts[right] < min_col_px:
        right -= 1

    # Map back to full-res coordinates
    left = left * 2
    top = top * 2
    right = min(w - 1, right * 2 + 1)
    bot = min(h - 1, bot * 2 + 1)

    if (right - left) < w * 0.15 or (bot - top) < h * 0.08:
        pad_x = int(w * 0.05)
        pad_y = int(h * 0.05)
    else:
        pad_x = int(w * pad_percent)
        pad_y = int(h * pad_percent)

    x0 = max(0, left - pad_x)
    y0 = max(0, top - pad_y)
    x1 = min(w, right + pad_x + 1)
    y1 = min(h, bot + pad_y + 1)
    return img.crop((x0, y0, x1, y1))


def fit_cover_3x4(src_path: str, dst_path: str, quality: int = 90, grayscale: bool = False) -> None:
    W, H = 1500, 2000
    canvas = Image.new("RGB", (W, H), (20, 18, 16))
    with Image.open(src_path) as raw:
        img = raw.convert("RGB")
        scale = min(W / float(img.width), H / float(img.height))
        dw = max(1, int(round(img.width * scale)))
        dh = max(1, int(round(img.height * scale)))
        resized = img.resize((dw, dh), RESAMPLE_LANCZOS)
        canvas.paste(resized, ((W - dw) // 2, (H - dh) // 2))
    if grayscale:
        canvas = apply_eink_grayscale_contrast(canvas, strong_paper_whiten=False)
    save_jpeg(canvas, dst_path, quality)


def _wrap_text(draw: ImageDraw.ImageDraw, text: str, font: ImageFont.FreeTypeFont, max_w: float) -> List[str]:
    words = text.split()
    if not words:
        return []
    lines: List[str] = []
    cur = words[0]
    for word in words[1:]:
        cand = cur + " " + word
        bbox = draw.textbbox((0, 0), cand, font=font)
        if (bbox[2] - bbox[0]) <= max_w:
            cur = cand
        else:
            lines.append(cur)
            cur = word
    lines.append(cur)
    return lines[:4]


def create_styled_cover(
    art_path: Optional[str],
    title: str,
    author: str,
    out_path: str,
    width: int = 1600,
    height: int = 2560,
    grayscale: bool = False,
) -> None:
    """Create a collector-edition cover with book artwork or editorial typographic background."""
    if not title or not title.strip():
        title = "Livro"

    scale_y = height / 2560.0
    scale_x = width / 1600.0
    s = min(scale_x, scale_y)

    has_art = bool(art_path and os.path.isfile(art_path))
    if has_art:
        canvas = Image.new("RGBA", (width, height), (24, 19, 16, 255))
        with Image.open(art_path) as raw_art:
            art = raw_art.convert("RGB")
            # Dimmed background fill
            bg_fill = art.resize((width, height), RESAMPLE_LANCZOS).convert("RGBA")
            dim = Image.new("RGBA", (width, height), (20, 15, 12, 145))
            canvas = Image.alpha_composite(bg_fill, dim)

            # Main centered artwork
            if width == 1500 and height == 2000:
                art_scale = (height - 220) / float(art.height)
                dy = 140
            else:
                art_scale = width / float(art.width)
                dy = 230
            dw = max(1, int(round(art.width * art_scale)))
            dh = max(1, int(round(art.height * art_scale)))
            dx = (width - dw) // 2
            resized_art = art.resize((dw, dh), RESAMPLE_LANCZOS).convert("RGBA")
            canvas.paste(resized_art, (dx, dy))

        # Top vignette gradient
        top_h = int(round(680 * scale_y))
        grad_top = Image.new("RGBA", (width, top_h), (0, 0, 0, 0))
        dtop = ImageDraw.Draw(grad_top)
        for y in range(top_h):
            t = y / float(max(1, top_h - 1))
            if t < 0.48:
                alpha = int(245 - (245 - 228) * (t / 0.48))
            elif t < 0.78:
                alpha = int(228 - (228 - 130) * ((t - 0.48) / 0.30))
            else:
                alpha = int(130 * (1.0 - (t - 0.78) / 0.22))
            dtop.line([(0, y), (width, y)], fill=(14, 11, 9, max(0, min(255, alpha))))
        canvas.alpha_composite(grad_top, (0, 0))

        # Bottom vignette gradient
        bot_h = int(round(460 * scale_y))
        grad_bot = Image.new("RGBA", (width, bot_h), (0, 0, 0, 0))
        dbot = ImageDraw.Draw(grad_bot)
        for y in range(bot_h):
            t = y / float(max(1, bot_h - 1))
            if t < 0.35:
                alpha = int(150 * (t / 0.35))
            elif t < 0.65:
                alpha = int(150 + (235 - 150) * ((t - 0.35) / 0.30))
            else:
                alpha = int(235 + (248 - 235) * ((t - 0.65) / 0.35))
            dbot.line([(0, y), (width, y)], fill=(14, 11, 9, max(0, min(255, alpha))))
        canvas.alpha_composite(grad_bot, (0, height - bot_h))
    else:
        # Deep editorial slate gradient
        canvas = Image.new("RGBA", (width, height), (20, 25, 34, 255))
        draw_bg = ImageDraw.Draw(canvas)
        for y in range(height):
            t = y / float(max(1, height - 1))
            r = int(26 + (14 - 26) * t)
            g = int(33 + (17 - 33) * t)
            b = int(44 + (23 - 44) * t)
            draw_bg.line([(0, y), (width, y)], fill=(r, g, b, 255))
        pad2 = int(round(72 * s))
        draw_bg.rectangle([pad2, pad2, width - pad2, height - pad2], outline=(226, 206, 174, 55), width=max(1, int(round(1.5 * s))))

    draw = ImageDraw.Draw(canvas)
    pad = int(round(42 * s))
    draw.rectangle([pad, pad, width - pad, height - pad], outline=(226, 206, 174, 95), width=max(1, int(round(2.4 * s))))

    title_upper = title.strip().upper()
    max_text_w = width - 220 * s
    title_px = int(round((102 if len(title_upper) <= 18 else (82 if len(title_upper) <= 32 else 66)) * s))
    f_title = _load_font(title_px, bold=True)
    f_author = _load_font(int(round(54 * s)), bold=False)

    title_lines = _wrap_text(draw, title_upper, f_title, max_text_w)
    title_y = int(round(160 * scale_y)) if has_art else int(round(height * 0.34))

    # Top hairline rule
    rule_w = int(round(210 * s))
    draw.line([(width // 2 - rule_w, title_y - int(round(34 * scale_y))), (width // 2 + rule_w, title_y - int(round(34 * scale_y)))],
              fill=(214, 192, 156, 155), width=max(1, int(round(2.0 * s))))

    cy = title_y
    line_step = int(round(title_px * 1.18))
    for line in title_lines:
        bbox = draw.textbbox((0, 0), line, font=f_title)
        lw = bbox[2] - bbox[0]
        cx = (width - lw) // 2
        draw.text((cx + int(round(3 * s)), cy + int(round(4 * s))), line, font=f_title, fill=(0, 0, 0, 185))
        draw.text((cx, cy), line, font=f_title, fill=(252, 245, 232, 255))
        cy += line_step

    if author and author.strip():
        auth_upper = author.strip().upper()
        auth_y = height - int(round(245 * scale_y))
        arule_w = int(round(240 * s))
        draw.line([(width // 2 - arule_w, auth_y - int(round(36 * scale_y))), (width // 2 + arule_w, auth_y - int(round(36 * scale_y)))],
                  fill=(214, 192, 156, 155), width=max(1, int(round(2.0 * s))))
        auth_lines = _wrap_text(draw, auth_upper, f_author, max_text_w)
        ay = auth_y
        for line in auth_lines[:2]:
            bbox = draw.textbbox((0, 0), line, font=f_author)
            lw = bbox[2] - bbox[0]
            cx = (width - lw) // 2
            draw.text((cx + int(round(2 * s)), ay + int(round(3 * s))), line, font=f_author, fill=(0, 0, 0, 180))
            draw.text((cx, ay), line, font=f_author, fill=(224, 204, 170, 255))
            ay += int(round(64 * s))

    rgb = canvas.convert("RGB")
    if grayscale:
        rgb = apply_eink_grayscale_contrast(rgb, strong_paper_whiten=False)
    save_jpeg(rgb, out_path, 92)
