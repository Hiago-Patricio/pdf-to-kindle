from dataclasses import dataclass, field
from typing import List, Optional


@dataclass
class ConvertOptions:
    input_pdf_path: str
    output_dir: str = ""
    output_format: str = "both"        # "both" | "epub" | "pdf"
    mode: str = "auto"                 # "auto" | "text" | "visual"
    cover_mode: str = "auto"           # "auto" | "generate" | "custom" | "none"
    custom_cover_path: str = ""
    grayscale_eink: bool = False
    jpeg_quality: int = 86
    pdf_font_size_pt: float = 10.2
    override_title: str = ""
    override_author: str = ""
    remove_blank_pages: bool = True
    auto_crop_margins: bool = True
    render_dpi_width: int = 1264       # Native Kindle Paperwhite width
    ui_lang: str = ""                  # "en" | "pt" (empty = auto)


@dataclass
class ConvertResult:
    success: bool = False
    mode_used: str = ""
    epub_path: Optional[str] = None
    pdf_path: Optional[str] = None
    original_bytes: int = 0
    epub_bytes: int = 0
    pdf_bytes: int = 0
    original_pages: int = 0
    sections_count: int = 0
    images_count: int = 0
    error_message: str = ""


@dataclass
class BookBlock:
    block_type: str  # "h2" | "p" | "quote" | "quote_author" | "footnote"
    html: str
    plain: str


@dataclass
class BookIllustration:
    image_file: str
    full_path: str
    pixel_w: int = 0
    pixel_h: int = 0
    caption_html: str = ""
    caption_plain: str = ""
    is_landscape_diagram: bool = False


@dataclass
class BookSection:
    sec_id: str
    file_name: str
    toc_title: str
    title: str
    subtitle: str = ""
    kind: str = "chapter"  # "front" | "chapter" | "visualpage"
    blocks: List[BookBlock] = field(default_factory=list)
    illustrations: List[BookIllustration] = field(default_factory=list)


@dataclass
class BookDocument:
    title: str
    author: str = ""
    language: str = "pt-BR"
    cover_epub_path: Optional[str] = None
    cover_pdf_path: Optional[str] = None
    is_visual_only: bool = False
    sections: List[BookSection] = field(default_factory=list)
