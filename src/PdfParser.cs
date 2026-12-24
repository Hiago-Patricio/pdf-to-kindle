using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PdfToKindle
{
    public class PdfParser
    {
        private byte[] _data;
        private string _latin;
        // Normal objects: objNum -> byte offset in _data
        private Dictionary<int, int> _xref = new Dictionary<int, int>();
        // Compressed objects in ObjStm: objNum -> (objStmNum, indexInStm)
        private Dictionary<int, Tuple<int, int>> _compXref = new Dictionary<int, Tuple<int, int>>();
        // Parsed ObjStm cache: objStmNum -> (objNum -> raw object text)
        private Dictionary<int, Dictionary<int, string>> _objStmCache = new Dictionary<int, Dictionary<int, string>>();

        private int _rootObj = -1;
        private int _infoObj = -1;
        private Dictionary<int, string> _objTextCache = new Dictionary<int, string>();
        private Dictionary<int, byte[]> _streamCache = new Dictionary<int, byte[]>();
        private Dictionary<int, FontInfo> _fontCache = new Dictionary<int, FontInfo>();
        private List<string> _warnings = new List<string>();

        public PdfParser(string path)
        {
            _data = File.ReadAllBytes(path);
            _latin = Encoding.GetEncoding(28591).GetString(_data);
            ParseXrefChain();
            if (_rootObj < 0) FallbackScanObjects();
        }

        // ---- XRef Table + XRef Stream (PDF 1.3 - 1.7) ----
        private void ParseXrefChain()
        {
            int idx = _latin.LastIndexOf("startxref", StringComparison.Ordinal);
            if (idx < 0) return;
            var m = Regex.Match(_latin.Substring(idx), @"startxref\s+(\d+)");
            if (!m.Success) return;

            int xrefPos = int.Parse(m.Groups[1].Value);
            var visited = new HashSet<int>();

            while (xrefPos > 0 && xrefPos < _data.Length && !visited.Contains(xrefPos))
            {
                visited.Add(xrefPos);
                // Skip whitespace
                while (xrefPos < _data.Length && _data[xrefPos] <= 32) xrefPos++;
                if (xrefPos + 4 >= _data.Length) break;

                if (_latin.Substring(xrefPos, 4) == "xref")
                {
                    xrefPos = ParseClassicXref(xrefPos);
                }
                else
                {
                    // PDF 1.5+ Cross-Reference Stream object
                    xrefPos = ParseXrefStream(xrefPos);
                }
            }
        }

        private int ParseClassicXref(int xrefPos)
        {
            int trailerIdx = _latin.IndexOf("trailer", xrefPos, StringComparison.Ordinal);
            if (trailerIdx < 0) return -1;

            string xrefSection = _latin.Substring(xrefPos, trailerIdx - xrefPos);
            var lines = xrefSection.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int li = 0;
            if (li < lines.Length && lines[li].Trim() == "xref") li++;
            while (li < lines.Length)
            {
                string line = lines[li].Trim();
                var hdr = Regex.Match(line, @"^(\d+)\s+(\d+)$");
                if (hdr.Success)
                {
                    int startObj = int.Parse(hdr.Groups[1].Value);
                    int count = int.Parse(hdr.Groups[2].Value);
                    li++;
                    for (int k = 0; k < count && li < lines.Length; k++, li++)
                    {
                        var ent = Regex.Match(lines[li].Trim(), @"^(\d{10})\s+(\d{5})\s+([nf])");
                        if (ent.Success && ent.Groups[3].Value == "n")
                        {
                            int objNum = startObj + k;
                            int offset = int.Parse(ent.Groups[1].Value);
                            if (!_xref.ContainsKey(objNum) && !_compXref.ContainsKey(objNum))
                                _xref[objNum] = offset;
                        }
                    }
                }
                else li++;
            }

            int dictStart = _latin.IndexOf("<<", trailerIdx, StringComparison.Ordinal);
            if (dictStart < 0) return -1;
            int dictEnd = FindMatchingDictEnd(_latin, dictStart);
            string trailerDict = _latin.Substring(dictStart, dictEnd - dictStart + 2);

            ReadTrailerRefs(trailerDict);

            // Hybrid-reference PDFs also point to /XRefStm
            var xrs = Regex.Match(trailerDict, @"/XRefStm\s+(\d+)");
            if (xrs.Success)
            {
                int stmPos = int.Parse(xrs.Groups[1].Value);
                if (stmPos > 0 && stmPos < _data.Length) ParseXrefStream(stmPos);
            }

            var pm = Regex.Match(trailerDict, @"/Prev\s+(\d+)");
            return pm.Success ? int.Parse(pm.Groups[1].Value) : -1;
        }

        private int ParseXrefStream(int pos)
        {
            int ds = _latin.IndexOf("<<", pos, Math.Min(64, _latin.Length - pos), StringComparison.Ordinal);
            if (ds < 0) return -1;
            int de = FindMatchingDictEnd(_latin, ds);
            string dict = _latin.Substring(ds, de - ds + 2);
            if (!dict.Contains("/XRef")) return -1;

            ReadTrailerRefs(dict);

            var wm = Regex.Match(dict, @"/W\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s*\]");
            if (!wm.Success) return -1;
            int w1 = int.Parse(wm.Groups[1].Value);
            int w2 = int.Parse(wm.Groups[2].Value);
            int w3 = int.Parse(wm.Groups[3].Value);
            int entrySize = w1 + w2 + w3;
            if (entrySize <= 0) return -1;

            int size = 0;
            var sm = Regex.Match(dict, @"/Size\s+(\d+)");
            if (sm.Success) size = int.Parse(sm.Groups[1].Value);

            var ranges = new List<Tuple<int, int>>();
            var im = Regex.Match(dict, @"/Index\s*\[([^\]]+)\]");
            if (im.Success)
            {
                var nums = Regex.Matches(im.Groups[1].Value, @"\d+").Cast<Match>().Select(x => int.Parse(x.Value)).ToList();
                for (int k = 0; k + 1 < nums.Count; k += 2)
                    ranges.Add(Tuple.Create(nums[k], nums[k + 1]));
            }
            else if (size > 0)
            {
                ranges.Add(Tuple.Create(0, size));
            }

            byte[] streamData = ReadStreamAt(pos, dict, true);
            if (streamData != null)
            {
                int off = 0;
                foreach (var rng in ranges)
                {
                    int startObj = rng.Item1;
                    int count = rng.Item2;
                    for (int k = 0; k < count && off + entrySize <= streamData.Length; k++)
                    {
                        int f1 = (w1 == 0) ? 1 : ReadBeInt(streamData, off, w1);
                        int f2 = ReadBeInt(streamData, off + w1, w2);
                        int f3 = ReadBeInt(streamData, off + w1 + w2, w3);
                        off += entrySize;

                        int objNum = startObj + k;
                        if (_xref.ContainsKey(objNum) || _compXref.ContainsKey(objNum)) continue;
                        if (f1 == 1) _xref[objNum] = f2;
                        else if (f1 == 2) _compXref[objNum] = Tuple.Create(f2, f3);
                    }
                }
            }

            var pm = Regex.Match(dict, @"/Prev\s+(\d+)");
            return pm.Success ? int.Parse(pm.Groups[1].Value) : -1;
        }

        private void ReadTrailerRefs(string dict)
        {
            if (_rootObj < 0)
            {
                var rm = Regex.Match(dict, @"/Root\s+(\d+)\s+\d+\s+R");
                if (rm.Success) _rootObj = int.Parse(rm.Groups[1].Value);
            }
            if (_infoObj < 0)
            {
                var im = Regex.Match(dict, @"/Info\s+(\d+)\s+\d+\s+R");
                if (im.Success) _infoObj = int.Parse(im.Groups[1].Value);
            }
        }

        private void FallbackScanObjects()
        {
            foreach (Match m in Regex.Matches(_latin, @"(?m)^(\d+)\s+0\s+obj\b"))
            {
                int objNum = int.Parse(m.Groups[1].Value);
                _xref[objNum] = m.Index;
                if (_rootObj < 0)
                {
                    int look = Math.Min(300, _latin.Length - m.Index);
                    string s = _latin.Substring(m.Index, look);
                    if (Regex.IsMatch(s, @"/Type\s*/Catalog\b")) _rootObj = objNum;
                }
            }
        }

        private static int ReadBeInt(byte[] buf, int off, int len)
        {
            int v = 0;
            for (int i = 0; i < len && off + i < buf.Length; i++)
                v = (v << 8) | buf[off + i];
            return v;
        }

        private int FindMatchingDictEnd(string s, int start)
        {
            if (start < 0 || start >= s.Length - 1) return start;
            int depth = 0;
            for (int i = start; i < s.Length - 1; i++)
            {
                if (s[i] == '<' && s[i + 1] == '<') { depth++; i++; }
                else if (s[i] == '>' && s[i + 1] == '>') { depth--; if (depth == 0) return i; i++; }
                else if (s[i] == '(')
                {
                    int p = 1; i++;
                    while (i < s.Length && p > 0)
                    {
                        if (s[i] == '\\') i += 2;
                        else if (s[i] == '(') { p++; i++; }
                        else if (s[i] == ')') { p--; i++; }
                        else i++;
                    }
                    i--;
                }
            }
            return start;
        }

        private string GetObjectRaw(int objNum)
        {
            string cached;
            if (_objTextCache.TryGetValue(objNum, out cached)) return cached;

            Tuple<int, int> comp;
            if (_compXref.TryGetValue(objNum, out comp))
            {
                var map = LoadObjStm(comp.Item1);
                string val;
                if (map != null && map.TryGetValue(objNum, out val))
                {
                    _objTextCache[objNum] = val;
                    return val;
                }
                return "";
            }

            int pos;
            if (!_xref.TryGetValue(objNum, out pos)) return "";
            int endIdx = _latin.IndexOf("endobj", pos, StringComparison.Ordinal);
            if (endIdx < 0) return "";
            int streamIdx = _latin.IndexOf("stream", pos, endIdx - pos, StringComparison.Ordinal);
            string raw = (streamIdx >= 0) ? _latin.Substring(pos, streamIdx - pos) : _latin.Substring(pos, endIdx - pos);
            _objTextCache[objNum] = raw;
            return raw;
        }

        private Dictionary<int, string> LoadObjStm(int stmObjNum)
        {
            Dictionary<int, string> cached;
            if (_objStmCache.TryGetValue(stmObjNum, out cached)) return cached;

            var dict = new Dictionary<int, string>();
            _objStmCache[stmObjNum] = dict;

            string d = GetObjectDict(stmObjNum);
            var nm = Regex.Match(d, @"/N\s+(\d+)");
            var fm = Regex.Match(d, @"/First\s+(\d+)");
            if (!nm.Success || !fm.Success) return dict;

            int n = int.Parse(nm.Groups[1].Value);
            int first = int.Parse(fm.Groups[1].Value);
            byte[] bytes = GetStreamBytes(stmObjNum, true);
            if (bytes == null || first > bytes.Length) return dict;

            string s = Encoding.GetEncoding(28591).GetString(bytes);
            string header = s.Substring(0, first);
            var nums = Regex.Matches(header, @"\d+").Cast<Match>().Select(x => int.Parse(x.Value)).ToList();
            var pairs = new List<Tuple<int, int>>();
            for (int i = 0; i < n && i * 2 + 1 < nums.Count; i++)
                pairs.Add(Tuple.Create(nums[i * 2], nums[i * 2 + 1]));

            for (int i = 0; i < pairs.Count; i++)
            {
                int oNum = pairs[i].Item1;
                int start = first + pairs[i].Item2;
                int end = (i + 1 < pairs.Count) ? (first + pairs[i + 1].Item2) : s.Length;
                if (start >= 0 && end >= start && end <= s.Length)
                    dict[oNum] = "obj " + s.Substring(start, end - start).Trim();
            }
            return dict;
        }

        private string GetObjectDict(int objNum)
        {
            string raw = GetObjectRaw(objNum);
            int ds = raw.IndexOf("<<", StringComparison.Ordinal);
            if (ds < 0) return raw;
            int de = FindMatchingDictEnd(raw, ds);
            return raw.Substring(ds, de - ds + 2);
        }

        private byte[] ReadStreamAt(int objPos, string header, bool decompress)
        {
            int streamKeyword = _latin.IndexOf("stream", objPos, StringComparison.Ordinal);
            if (streamKeyword < 0) return null;
            int dataStart = streamKeyword + 6;
            if (dataStart + 1 < _data.Length && _data[dataStart] == '\r' && _data[dataStart + 1] == '\n') dataStart += 2;
            else if (dataStart < _data.Length && (_data[dataStart] == '\n' || _data[dataStart] == '\r')) dataStart += 1;

            int length = -1;
            var lmRef = Regex.Match(header, @"/Length\s+(\d+)\s+\d+\s+R");
            if (lmRef.Success)
            {
                string lRaw = GetObjectRaw(int.Parse(lmRef.Groups[1].Value));
                var numM = Regex.Match(lRaw, @"obj\s+(\d+)");
                if (numM.Success) length = int.Parse(numM.Groups[1].Value);
            }
            else
            {
                var lm = Regex.Match(header, @"/Length\s+(\d+)");
                if (lm.Success) length = int.Parse(lm.Groups[1].Value);
            }
            if (length < 0 || dataStart + length > _data.Length)
            {
                int endStream = _latin.IndexOf("endstream", dataStart, StringComparison.Ordinal);
                if (endStream < 0) return null;
                length = endStream - dataStart;
                while (length > 0 && (_data[dataStart + length - 1] == '\n' || _data[dataStart + length - 1] == '\r')) length--;
            }

            byte[] rawBytes = new byte[Math.Max(0, length)];
            Array.Copy(_data, dataStart, rawBytes, 0, Math.Min(rawBytes.Length, _data.Length - dataStart));
            if (!decompress) return rawBytes;

            byte[] cur = rawBytes;
            if (header.Contains("/ASCIIHexDecode")) cur = DecodeAsciiHex(cur);
            if (header.Contains("/FlateDecode")) cur = DecompressFlate(cur, header);
            return cur;
        }

        private byte[] GetStreamBytes(int objNum, bool decompress = true)
        {
            byte[] cached;
            if (decompress && _streamCache.TryGetValue(objNum, out cached)) return cached;
            int pos;
            if (!_xref.TryGetValue(objNum, out pos)) return null;
            string header = GetObjectRaw(objNum);
            byte[] res = ReadStreamAt(pos, header, decompress);
            if (decompress && res != null) _streamCache[objNum] = res;
            return res;
        }

        private byte[] DecodeAsciiHex(byte[] raw)
        {
            var sb = new StringBuilder();
            foreach (byte b in raw)
            {
                if (b == '>') break;
                char c = (char)b;
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')) sb.Append(c);
            }
            string h = sb.ToString();
            if (h.Length % 2 == 1) h += "0";
            byte[] res = new byte[h.Length / 2];
            for (int i = 0; i < res.Length; i++) res[i] = Convert.ToByte(h.Substring(i * 2, 2), 16);
            return res;
        }

        private byte[] DecompressFlate(byte[] rawBytes, string header)
        {
            if (rawBytes == null || rawBytes.Length < 2) return rawBytes;
            byte[] inflated = null;
            // Try zlib (skip 2-byte header) first, then raw deflate
            foreach (int skip in new[] { 2, 0 })
            {
                try
                {
                    using (var ms = new MemoryStream(rawBytes, skip, rawBytes.Length - skip))
                    using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
                    using (var outMs = new MemoryStream())
                    {
                        ds.CopyTo(outMs);
                        inflated = outMs.ToArray();
                        break;
                    }
                }
                catch { }
            }
            if (inflated == null) return rawBytes;

            // Check /DecodeParms /Predictor (PNG predictors 10-15 & TIFF predictor 2)
            var predM = Regex.Match(header, @"/Predictor\s+(\d+)");
            if (predM.Success)
            {
                int pred = int.Parse(predM.Groups[1].Value);
                if (pred >= 10)
                {
                    int cols = 1, colors = 1, bpc = 8;
                    var cm = Regex.Match(header, @"/Columns\s+(\d+)"); if (cm.Success) cols = int.Parse(cm.Groups[1].Value);
                    var colm = Regex.Match(header, @"/Colors\s+(\d+)"); if (colm.Success) colors = int.Parse(colm.Groups[1].Value);
                    var bm = Regex.Match(header, @"/BitsPerComponent\s+(\d+)"); if (bm.Success) bpc = int.Parse(bm.Groups[1].Value);
                    inflated = UndoPngPredictor(inflated, cols, colors, bpc);
                }
            }
            return inflated;
        }

        private static byte[] UndoPngPredictor(byte[] data, int columns, int colors, int bpc)
        {
            int bpp = Math.Max(1, (colors * bpc + 7) / 8);
            int rowBytes = (columns * colors * bpc + 7) / 8;
            int stride = rowBytes + 1;
            int rows = data.Length / stride;
            byte[] outBuf = new byte[rows * rowBytes];

            for (int r = 0; r < rows; r++)
            {
                int srcOff = r * stride;
                int dstOff = r * rowBytes;
                byte filter = data[srcOff];
                for (int i = 0; i < rowBytes; i++)
                {
                    byte x = data[srcOff + 1 + i];
                    byte a = (i >= bpp) ? outBuf[dstOff + i - bpp] : (byte)0;
                    byte b = (r > 0) ? outBuf[dstOff - rowBytes + i] : (byte)0;
                    byte c = (r > 0 && i >= bpp) ? outBuf[dstOff - rowBytes + i - bpp] : (byte)0;
                    byte val = x;
                    if (filter == 1) val = (byte)(x + a);
                    else if (filter == 2) val = (byte)(x + b);
                    else if (filter == 3) val = (byte)(x + ((a + b) >> 1));
                    else if (filter == 4) val = (byte)(x + Paeth(a, b, c));
                    outBuf[dstOff + i] = val;
                }
            }
            return outBuf;
        }

        private static byte Paeth(byte a, byte b, byte c)
        {
            int p = a + b - c;
            int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            if (pa <= pb && pa <= pc) return a;
            if (pb <= pc) return b;
            return c;
        }

        // ---- Metadata Decoding ----
        private string ReadInfoField(string infoDict, string key)
        {
            if (string.IsNullOrEmpty(infoDict)) return null;
            // Hex string form: /Title <FEFF...>
            var hm = Regex.Match(infoDict, "/" + key + @"\s*<([0-9A-Fa-f\s]+)>");
            if (hm.Success)
            {
                string hex = Regex.Replace(hm.Groups[1].Value, @"\s+", "");
                if (hex.Length % 2 == 1) hex += "0";
                byte[] buf = new byte[hex.Length / 2];
                for (int i = 0; i < buf.Length; i++) buf[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
                if (buf.Length >= 2 && buf[0] == 0xFE && buf[1] == 0xFF)
                    return Encoding.BigEndianUnicode.GetString(buf, 2, buf.Length - 2).Trim('\0', ' ');
                return Encoding.GetEncoding(1252).GetString(buf).Trim('\0', ' ');
            }
            // Literal string form: /Title (Some Title)
            int ki = infoDict.IndexOf("/" + key, StringComparison.Ordinal);
            if (ki < 0) return null;
            int pi = ki + key.Length + 1;
            while (pi < infoDict.Length && infoDict[pi] <= 32) pi++;
            if (pi >= infoDict.Length || infoDict[pi] != '(') return null;
            pi++;
            var ms = new MemoryStream();
            int depth = 1;
            while (pi < infoDict.Length && depth > 0)
            {
                char ch = infoDict[pi++];
                if (ch == '\\' && pi < infoDict.Length)
                {
                    char e = infoDict[pi++];
                    if (e == 'n') ms.WriteByte((byte)'\n');
                    else if (e == 'r') ms.WriteByte((byte)'\r');
                    else if (e == 't') ms.WriteByte((byte)'\t');
                    else if (e >= '0' && e <= '7')
                    {
                        int oct = e - '0';
                        for (int k = 0; k < 2 && pi < infoDict.Length && infoDict[pi] >= '0' && infoDict[pi] <= '7'; k++)
                            oct = (oct << 3) | (infoDict[pi++] - '0');
                        ms.WriteByte((byte)(oct & 0xFF));
                    }
                    else ms.WriteByte((byte)e);
                }
                else if (ch == '(') { depth++; ms.WriteByte((byte)ch); }
                else if (ch == ')') { depth--; if (depth > 0) ms.WriteByte((byte)ch); }
                else ms.WriteByte((byte)ch);
            }
            byte[] raw = ms.ToArray();
            if (raw.Length >= 2 && raw[0] == 0xFE && raw[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(raw, 2, raw.Length - 2).Trim('\0', ' ');
            return Encoding.GetEncoding(1252).GetString(raw).Trim('\0', ' ');
        }

        // ---- Page Tree ----
        private List<Tuple<int, double, double>> GetAllPageObjects()
        {
            var pages = new List<Tuple<int, double, double>>();
            if (_rootObj < 0) return pages;
            string rootDict = GetObjectDict(_rootObj);
            var pm = Regex.Match(rootDict, @"/Pages\s+(\d+)\s+\d+\s+R");
            if (!pm.Success) return pages;
            CollectPages(int.Parse(pm.Groups[1].Value), 595.0, 842.0, pages);
            return pages;
        }

        private void ParseBox(string d, string key, ref double w, ref double h)
        {
            var m = Regex.Match(d, "/" + key + @"\s*\[\s*([-\d\.]+)\s+([-\d\.]+)\s+([-\d\.]+)\s+([-\d\.]+)\s*\]");
            if (m.Success)
            {
                double x0 = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                double y0 = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                double x1 = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                double y1 = double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
                if (x1 - x0 > 50 && y1 - y0 > 50) { w = x1 - x0; h = y1 - y0; }
            }
        }

        private void CollectPages(int nodeObj, double inhW, double inhH, List<Tuple<int, double, double>> pages)
        {
            string d = GetObjectDict(nodeObj);
            ParseBox(d, "MediaBox", ref inhW, ref inhH);
            ParseBox(d, "CropBox", ref inhW, ref inhH);

            if (Regex.IsMatch(d, @"/Type\s*/Page\b(?!s)"))
            {
                pages.Add(Tuple.Create(nodeObj, inhW, inhH));
                return;
            }
            string kidsStr = null;
            var kmRef = Regex.Match(d, @"/Kids\s+(\d+)\s+\d+\s+R");
            if (kmRef.Success)
            {
                string arrObj = GetObjectRaw(int.Parse(kmRef.Groups[1].Value));
                var am = Regex.Match(arrObj, @"\[([^\]]+)\]");
                if (am.Success) kidsStr = am.Groups[1].Value;
            }
            else
            {
                var km = Regex.Match(d, @"/Kids\s*\[([^\]]+)\]");
                if (km.Success) kidsStr = km.Groups[1].Value;
            }
            if (kidsStr != null)
            {
                foreach (Match m in Regex.Matches(kidsStr, @"(\d+)\s+\d+\s+R"))
                    CollectPages(int.Parse(m.Groups[1].Value), inhW, inhH, pages);
            }
        }

        // ---- Fonts & CMaps ----
        private class FontInfo
        {
            public string BaseFont = "";
            public bool IsBold, IsItalic, IsTwoByte;
            public string BaseEncoding = "WinAnsi";
            public Dictionary<int, string> ToUnicode = new Dictionary<int, string>();
            public Dictionary<int, string> DiffMap = new Dictionary<int, string>();
        }

        private static readonly Dictionary<string, string> GlyphMap = new Dictionary<string, string>
        {
            {"space"," "},{"exclam","!"},{"quotedbl","\""},{"numbersign","#"},{"dollar","$"},{"percent","%"},
            {"ampersand","&"},{"quotesingle","'"},{"parenleft","("},{"parenright",")"},{"asterisk","*"},{"plus","+"},
            {"comma",","},{"hyphen","-"},{"period","."},{"slash","/"},{"zero","0"},{"one","1"},{"two","2"},{"three","3"},
            {"four","4"},{"five","5"},{"six","6"},{"seven","7"},{"eight","8"},{"nine","9"},{"colon",":"},{"semicolon",";"},
            {"less","<"},{"equal","="},{"greater",">"},{"question","?"},{"at","@"},
            {"bracketleft","["},{"backslash","\\"},{"bracketright","]"},{"asciicircum","^"},{"underscore","_"},{"grave","`"},
            {"braceleft","{"},{"bar","|"},{"braceright","}"},{"asciitilde","~"},
            {"Agrave","À"},{"Aacute","Á"},{"Acircumflex","Â"},{"Atilde","Ã"},{"Adieresis","Ä"},{"Aring","Å"},{"AE","Æ"},
            {"Ccedilla","Ç"},{"Egrave","È"},{"Eacute","É"},{"Ecircumflex","Ê"},{"Edieresis","Ë"},
            {"Igrave","Ì"},{"Iacute","Í"},{"Icircumflex","Î"},{"Idieresis","Ï"},{"Eth","Ð"},{"Ntilde","Ñ"},
            {"Ograve","Ò"},{"Oacute","Ó"},{"Ocircumflex","Ô"},{"Otilde","Õ"},{"Odieresis","Ö"},{"multiply","×"},{"Oslash","Ø"},
            {"Ugrave","Ù"},{"Uacute","Ú"},{"Ucircumflex","Û"},{"Udieresis","Ü"},{"Yacute","Ý"},{"Thorn","Þ"},{"germandbls","ß"},
            {"agrave","à"},{"aacute","á"},{"acircumflex","â"},{"atilde","ã"},{"adieresis","ä"},{"aring","å"},{"ae","æ"},
            {"ccedilla","ç"},{"egrave","è"},{"eacute","é"},{"ecircumflex","ê"},{"edieresis","ë"},
            {"igrave","ì"},{"iacute","í"},{"icircumflex","î"},{"idieresis","ï"},{"eth","ð"},{"ntilde","ñ"},
            {"ograve","ò"},{"oacute","ó"},{"ocircumflex","ô"},{"otilde","õ"},{"odieresis","ö"},{"divide","÷"},{"oslash","ø"},
            {"ugrave","ù"},{"uacute","ú"},{"ucircumflex","û"},{"udieresis","ü"},{"yacute","ý"},{"thorn","þ"},{"ydieresis","ÿ"},
            {"endash","–"},{"emdash","—"},{"quoteleft","‘"},{"quoteright","’"},{"quotedblleft","“"},{"quotedblright","”"},
            {"ellipsis","…"},{"bullet","•"},{"copyright","©"},{"registered","®"},{"trademark","™"},{"degree","°"},
            {"ordfeminine","ª"},{"ordmasculine","º"},{"guillemotleft","«"},{"guillemotright","»"},{"section","§"},
            {"fi","fi"},{"fl","fl"},{"ff","ff"},{"ffi","ffi"},{"ffl","ffl"},{"minus","−"},{"nbspace"," "},{"uni00A0"," "}
        };

        private FontInfo LoadFont(int objNum)
        {
            FontInfo cached;
            if (_fontCache.TryGetValue(objNum, out cached)) return cached;
            var fi = new FontInfo();
            string d = GetObjectDict(objNum);

            var bf = Regex.Match(d, @"/BaseFont\s*/([^\s/\[\]<>()]+)");
            if (bf.Success) fi.BaseFont = bf.Groups[1].Value;
            string bfl = fi.BaseFont.ToLowerInvariant();
            fi.IsBold = bfl.Contains("bold") || bfl.Contains("black") || bfl.Contains("heavy") || bfl.Contains("semibold") || bfl.Contains("demi");
            fi.IsItalic = bfl.Contains("italic") || bfl.Contains("oblique") || bfl.EndsWith("it");

            var fdRef = Regex.Match(d, @"/FontDescriptor\s+(\d+)\s+\d+\s+R");
            if (fdRef.Success)
            {
                string fd = GetObjectDict(int.Parse(fdRef.Groups[1].Value));
                var fl = Regex.Match(fd, @"/Flags\s+(\d+)");
                if (fl.Success)
                {
                    int flags = int.Parse(fl.Groups[1].Value);
                    if ((flags & 64) != 0) fi.IsItalic = true;
                    if ((flags & 262144) != 0) fi.IsBold = true;
                }
                var fw = Regex.Match(fd, @"/FontWeight\s+(\d+)");
                if (fw.Success && int.Parse(fw.Groups[1].Value) >= 600) fi.IsBold = true;
            }

            if (d.Contains("/Type0") || d.Contains("/Identity-H"))
            {
                fi.IsTwoByte = true;
                var dfm = Regex.Match(d, @"/DescendantFonts\s*\[\s*(\d+)\s+\d+\s+R");
                if (dfm.Success)
                {
                    string dd = GetObjectDict(int.Parse(dfm.Groups[1].Value));
                    var dbf = Regex.Match(dd, @"/BaseFont\s*/([^\s/\[\]<>()]+)");
                    if (dbf.Success)
                    {
                        string dbfl = dbf.Groups[1].Value.ToLowerInvariant();
                        if (dbfl.Contains("bold") || dbfl.Contains("black") || dbfl.Contains("semibold")) fi.IsBold = true;
                        if (dbfl.Contains("italic") || dbfl.Contains("oblique")) fi.IsItalic = true;
                    }
                }
            }

            var tuRef = Regex.Match(d, @"/ToUnicode\s+(\d+)\s+\d+\s+R");
            if (tuRef.Success)
            {
                byte[] cmapBytes = GetStreamBytes(int.Parse(tuRef.Groups[1].Value));
                if (cmapBytes != null) ParseCMap(Encoding.GetEncoding(28591).GetString(cmapBytes), fi);
            }

            if (d.Contains("/MacRomanEncoding")) fi.BaseEncoding = "MacRoman";
            else if (d.Contains("/WinAnsiEncoding")) fi.BaseEncoding = "WinAnsi";

            string encDict = null;
            var encRef = Regex.Match(d, @"/Encoding\s+(\d+)\s+\d+\s+R");
            if (encRef.Success) encDict = GetObjectDict(int.Parse(encRef.Groups[1].Value));
            else if (d.Contains("/Encoding"))
            {
                int ei = d.IndexOf("/Encoding", StringComparison.Ordinal);
                int es = d.IndexOf("<<", ei, Math.Min(30, d.Length - ei), StringComparison.Ordinal);
                if (es >= 0) encDict = d.Substring(es, FindMatchingDictEnd(d, es) - es + 2);
            }
            if (encDict != null)
            {
                if (encDict.Contains("/MacRomanEncoding")) fi.BaseEncoding = "MacRoman";
                else if (encDict.Contains("/WinAnsiEncoding")) fi.BaseEncoding = "WinAnsi";
                var diffM = Regex.Match(encDict, @"/Differences\s*\[([^\]]+)\]");
                if (diffM.Success)
                {
                    int code = 0;
                    foreach (Match tok in Regex.Matches(diffM.Groups[1].Value, @"(\d+|/[^\s/\[\]]+)"))
                    {
                        string v = tok.Value;
                        if (v.StartsWith("/"))
                        {
                            string g = v.Substring(1);
                            string mapped;
                            if (g.Length == 1) fi.DiffMap[code] = g;
                            else if (GlyphMap.TryGetValue(g, out mapped)) fi.DiffMap[code] = mapped;
                            else if (g.StartsWith("uni") && g.Length == 7)
                            {
                                int cp;
                                if (int.TryParse(g.Substring(3), NumberStyles.HexNumber, null, out cp))
                                    fi.DiffMap[code] = char.ConvertFromUtf32(cp);
                            }
                            code++;
                        }
                        else code = int.Parse(v);
                    }
                }
            }

            _fontCache[objNum] = fi;
            return fi;
        }

        private static string HexToUnicode(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return "";
            if (hex.Length % 2 == 1) hex = "0" + hex;
            if (hex.Length == 2) return ((char)Convert.ToInt32(hex, 16)).ToString();
            var sb = new StringBuilder();
            for (int i = 0; i + 4 <= hex.Length; i += 4)
                sb.Append((char)Convert.ToInt32(hex.Substring(i, 4), 16));
            return sb.ToString();
        }

        private void ParseCMap(string cmap, FontInfo fi)
        {
            var csr = Regex.Match(cmap, @"begincodespacerange(.*?)endcodespacerange", RegexOptions.Singleline);
            if (csr.Success)
            {
                var hm = Regex.Match(csr.Groups[1].Value, @"<([0-9A-Fa-f]+)>");
                if (hm.Success && hm.Groups[1].Value.Length == 4) fi.IsTwoByte = true;
                else if (hm.Success && hm.Groups[1].Value.Length == 2) fi.IsTwoByte = false;
            }

            foreach (Match sec in Regex.Matches(cmap, @"beginbfchar(.*?)endbfchar", RegexOptions.Singleline))
            {
                foreach (Match m in Regex.Matches(sec.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f\s]+)>"))
                {
                    int src = Convert.ToInt32(m.Groups[1].Value, 16);
                    string dstRaw = m.Groups[2].Value.Trim();
                    if (dstRaw.Contains(" ") || dstRaw.Contains("\t") || dstRaw.Contains("\n"))
                    {
                        var parts = Regex.Split(dstRaw, @"\s+");
                        if (parts.Any(p => p.Equals("0020", StringComparison.OrdinalIgnoreCase))) fi.ToUnicode[src] = " ";
                        else if (parts.Any(p => p.Equals("002d", StringComparison.OrdinalIgnoreCase))) fi.ToUnicode[src] = "-";
                        else fi.ToUnicode[src] = HexToUnicode(parts[0]);
                    }
                    else fi.ToUnicode[src] = HexToUnicode(dstRaw);
                }
            }

            foreach (Match sec in Regex.Matches(cmap, @"beginbfrange(.*?)endbfrange", RegexOptions.Singleline))
            {
                string body = sec.Groups[1].Value;
                foreach (Match m in Regex.Matches(body, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*\[([^\]]+)\]"))
                {
                    int s1 = Convert.ToInt32(m.Groups[1].Value, 16);
                    var dests = Regex.Matches(m.Groups[3].Value, @"<([0-9A-Fa-f]+)>");
                    for (int i = 0; i < dests.Count; i++)
                        fi.ToUnicode[s1 + i] = HexToUnicode(dests[i].Groups[1].Value);
                }
                foreach (Match m in Regex.Matches(body, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
                {
                    int s1 = Convert.ToInt32(m.Groups[1].Value, 16);
                    int s2 = Convert.ToInt32(m.Groups[2].Value, 16);
                    string dstHex = m.Groups[3].Value;
                    if (dstHex.Length > 8 || s2 - s1 > 65535) continue;
                    int baseVal = Convert.ToInt32(dstHex, 16);
                    for (int c = s1; c <= s2; c++)
                    {
                        int v = baseVal + (c - s1);
                        if (dstHex.Length <= 4) fi.ToUnicode[c] = ((char)v).ToString();
                        else fi.ToUnicode[c] = HexToUnicode(v.ToString("X" + dstHex.Length));
                    }
                }
            }
        }

        private string DecodePdfString(byte[] raw, FontInfo fi)
        {
            if (fi == null) return Encoding.GetEncoding(1252).GetString(raw);
            var baseEnc = (fi.BaseEncoding == "MacRoman") ? Encoding.GetEncoding(10000) : Encoding.GetEncoding(1252);
            var sb = new StringBuilder();
            if (fi.ToUnicode.Count > 0)
            {
                if (fi.IsTwoByte)
                {
                    for (int i = 0; i + 1 < raw.Length; i += 2)
                    {
                        int code = (raw[i] << 8) | raw[i + 1];
                        string s;
                        if (fi.ToUnicode.TryGetValue(code, out s)) sb.Append(s);
                        else if (code == 0) continue;
                        else sb.Append((char)code);
                    }
                }
                else
                {
                    for (int i = 0; i < raw.Length; i++)
                    {
                        int code = raw[i];
                        string s;
                        if (fi.ToUnicode.TryGetValue(code, out s)) sb.Append(s);
                        else if (fi.DiffMap.TryGetValue(code, out s)) sb.Append(s);
                        else sb.Append(baseEnc.GetString(new[] { raw[i] }));
                    }
                }
                return sb.ToString();
            }
            for (int i = 0; i < raw.Length; i++)
            {
                int code = raw[i];
                string s;
                if (fi.DiffMap.TryGetValue(code, out s)) sb.Append(s);
                else sb.Append(baseEnc.GetString(new[] { raw[i] }));
            }
            return sb.ToString();
        }

        // ---- Content Stream Tokenizer & Interpreter ----
        private class Tok
        {
            public string Type, Val;
            public byte[] Bytes;
            public List<Tok> Arr;
        }

        private List<Tok> TokenizeContent(byte[] content)
        {
            var list = new List<Tok>();
            int i = 0, n = content.Length;
            while (i < n)
            {
                byte b = content[i];
                if (b <= 32) { i++; continue; }
                if (b == '%') { while (i < n && content[i] != '\n' && content[i] != '\r') i++; continue; }
                if (b == '(')
                {
                    i++;
                    var ms = new MemoryStream();
                    int depth = 1;
                    while (i < n && depth > 0)
                    {
                        byte c = content[i++];
                        if (c == '\\' && i < n)
                        {
                            byte e = content[i++];
                            if (e == 'n') ms.WriteByte((byte)'\n');
                            else if (e == 'r') ms.WriteByte((byte)'\r');
                            else if (e == 't') ms.WriteByte((byte)'\t');
                            else if (e == 'b') ms.WriteByte((byte)'\b');
                            else if (e == 'f') ms.WriteByte((byte)'\f');
                            else if (e == '(' || e == ')' || e == '\\') ms.WriteByte(e);
                            else if (e == '\r') { if (i < n && content[i] == '\n') i++; }
                            else if (e == '\n') { }
                            else if (e >= '0' && e <= '7')
                            {
                                int oct = e - '0';
                                for (int k = 0; k < 2 && i < n && content[i] >= '0' && content[i] <= '7'; k++)
                                    oct = (oct << 3) | (content[i++] - '0');
                                ms.WriteByte((byte)(oct & 0xFF));
                            }
                            else ms.WriteByte(e);
                        }
                        else if (c == '(') { depth++; ms.WriteByte(c); }
                        else if (c == ')') { depth--; if (depth > 0) ms.WriteByte(c); }
                        else ms.WriteByte(c);
                    }
                    list.Add(new Tok { Type = "str", Bytes = ms.ToArray() });
                    continue;
                }
                if (b == '<')
                {
                    if (i + 1 < n && content[i + 1] == '<')
                    {
                        int d = 1; i += 2;
                        while (i < n - 1 && d > 0)
                        {
                            if (content[i] == '<' && content[i + 1] == '<') { d++; i += 2; }
                            else if (content[i] == '>' && content[i + 1] == '>') { d--; i += 2; }
                            else i++;
                        }
                        continue;
                    }
                    i++;
                    var sb = new StringBuilder();
                    while (i < n && content[i] != '>')
                    {
                        char c = (char)content[i++];
                        if (!char.IsWhiteSpace(c)) sb.Append(c);
                    }
                    if (i < n) i++;
                    string hex = sb.ToString();
                    if (hex.Length % 2 == 1) hex += "0";
                    byte[] buf = new byte[hex.Length / 2];
                    for (int k = 0; k < buf.Length; k++)
                    {
                        byte parsed;
                        byte.TryParse(hex.Substring(k * 2, 2), NumberStyles.HexNumber, null, out parsed);
                        buf[k] = parsed;
                    }
                    list.Add(new Tok { Type = "str", Bytes = buf });
                    continue;
                }
                if (b == '[')
                {
                    i++;
                    int start = i, depth = 1;
                    while (i < n && depth > 0)
                    {
                        if (content[i] == '(')
                        {
                            i++; int pd = 1;
                            while (i < n && pd > 0) { if (content[i] == '\\') i += 2; else if (content[i] == '(') { pd++; i++; } else if (content[i] == ')') { pd--; i++; } else i++; }
                        }
                        else if (content[i] == '[') { depth++; i++; }
                        else if (content[i] == ']') { depth--; i++; }
                        else i++;
                    }
                    byte[] inner = new byte[Math.Max(0, i - 1 - start)];
                    Array.Copy(content, start, inner, 0, inner.Length);
                    list.Add(new Tok { Type = "arr", Arr = TokenizeContent(inner) });
                    continue;
                }
                if (b == '/')
                {
                    i++;
                    var sb = new StringBuilder();
                    while (i < n && content[i] > 32 && content[i] != '/' && content[i] != '[' && content[i] != ']' && content[i] != '(' && content[i] != ')' && content[i] != '<' && content[i] != '>')
                        sb.Append((char)content[i++]);
                    list.Add(new Tok { Type = "name", Val = sb.ToString() });
                    continue;
                }
                {
                    var sb = new StringBuilder();
                    while (i < n && content[i] > 32 && content[i] != '/' && content[i] != '[' && content[i] != ']' && content[i] != '(' && content[i] != ')' && content[i] != '<' && content[i] != '>')
                        sb.Append((char)content[i++]);
                    string s = sb.ToString();
                    double dv;
                    if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out dv))
                        list.Add(new Tok { Type = "num", Val = s });
                    else
                        list.Add(new Tok { Type = "op", Val = s });
                }
            }
            return list;
        }

        private static double[] MatMul(double[] a, double[] b)
        {
            return new double[] {
                a[0]*b[0] + a[1]*b[2],
                a[0]*b[1] + a[1]*b[3],
                a[2]*b[0] + a[3]*b[2],
                a[2]*b[1] + a[3]*b[3],
                a[4]*b[0] + a[5]*b[2] + b[4],
                a[4]*b[1] + a[5]*b[3] + b[5]
            };
        }

        private string ResolveDictText(string parentDict, string key)
        {
            if (string.IsNullOrEmpty(parentDict)) return "";
            var refM = Regex.Match(parentDict, "/" + key + @"\s+(\d+)\s+\d+\s+R");
            if (refM.Success) return GetObjectDict(int.Parse(refM.Groups[1].Value));
            int ki = parentDict.IndexOf("/" + key, StringComparison.Ordinal);
            if (ki < 0) return "";
            int ds = parentDict.IndexOf("<<", ki, StringComparison.Ordinal);
            if (ds < 0 || ds - ki > key.Length + 8) return "";
            int de = FindMatchingDictEnd(parentDict, ds);
            return parentDict.Substring(ds, de - ds + 2);
        }

        private string SaveImageObject(int objNum, string outDir, int pageNum, int imgIdx, out int pw, out int ph)
        {
            pw = 0; ph = 0;
            try
            {
                string d = GetObjectDict(objNum);
                var wm = Regex.Match(d, @"/Width\s+(\d+)");
                var hm = Regex.Match(d, @"/Height\s+(\d+)");
                if (!wm.Success || !hm.Success) return null;
                pw = int.Parse(wm.Groups[1].Value);
                ph = int.Parse(hm.Groups[1].Value);
                // Ignore tiny decorative 1px/mask/icon images (< 40px)
                if (pw < 40 || ph < 40) return null;

                string baseName = string.Format("p{0:D4}_img{1}", pageNum, imgIdx);

                if (d.Contains("/DCTDecode") && !d.Contains("/FlateDecode"))
                {
                    byte[] jpg = GetStreamBytes(objNum, false);
                    if (jpg == null || jpg.Length < 100) return null;
                    string fp = Path.Combine(outDir, baseName + ".jpg");
                    File.WriteAllBytes(fp, jpg);
                    return baseName + ".jpg";
                }

                string csSpec = "";
                var csRef = Regex.Match(d, @"/ColorSpace\s+(\d+)\s+\d+\s+R");
                if (csRef.Success) csSpec = GetObjectRaw(int.Parse(csRef.Groups[1].Value));
                else
                {
                    var csDirect = Regex.Match(d, @"/ColorSpace\s*(\[[^\]]+\]|/[A-Za-z0-9]+)");
                    if (csDirect.Success) csSpec = csDirect.Groups[1].Value;
                }

                byte[] pixels = GetStreamBytes(objNum, true);
                if (pixels == null || pixels.Length == 0) return null;

                int channels = 3;
                bool isIndexed = false;
                byte[] palette = null;

                if (csSpec.Contains("/DeviceGray")) channels = 1;
                else if (csSpec.Contains("/DeviceCMYK")) channels = 4;
                else if (csSpec.Contains("/ICCBased"))
                {
                    var iccRef = Regex.Match(csSpec, @"(\d+)\s+\d+\s+R");
                    if (iccRef.Success)
                    {
                        string iccD = GetObjectDict(int.Parse(iccRef.Groups[1].Value));
                        var nm = Regex.Match(iccD, @"/N\s+(\d+)");
                        if (nm.Success) channels = int.Parse(nm.Groups[1].Value);
                    }
                }
                else if (csSpec.Contains("/Indexed"))
                {
                    isIndexed = true;
                    var lookRef = Regex.Match(csSpec, @"/Indexed\s+.*?\s+\d+\s+(\d+)\s+\d+\s+R");
                    if (lookRef.Success) palette = GetStreamBytes(int.Parse(lookRef.Groups[1].Value), true);
                    else
                    {
                        var hexM = Regex.Match(csSpec, @"<([0-9A-Fa-f\s]+)>");
                        if (hexM.Success)
                        {
                            string h = Regex.Replace(hexM.Groups[1].Value, @"\s+", "");
                            palette = new byte[h.Length / 2];
                            for (int k = 0; k < palette.Length; k++) palette[k] = Convert.ToByte(h.Substring(k * 2, 2), 16);
                        }
                    }
                }

                byte[] alpha = null;
                var smRef = Regex.Match(d, @"/SMask\s+(\d+)\s+\d+\s+R");
                if (smRef.Success) alpha = GetStreamBytes(int.Parse(smRef.Groups[1].Value), true);

                using (var bmp = new Bitmap(pw, ph, PixelFormat.Format24bppRgb))
                {
                    var rect = new Rectangle(0, 0, pw, ph);
                    var bd = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                    byte[] dst = new byte[bd.Stride * ph];

                    for (int y = 0; y < ph; y++)
                    {
                        int dstRow = y * bd.Stride;
                        for (int x = 0; x < pw; x++)
                        {
                            int pi = y * pw + x;
                            byte r = 255, g = 255, b = 255;
                            if (isIndexed && palette != null)
                            {
                                if (pi < pixels.Length)
                                {
                                    int idx = pixels[pi] * 3;
                                    if (idx + 2 < palette.Length) { r = palette[idx]; g = palette[idx + 1]; b = palette[idx + 2]; }
                                }
                            }
                            else if (channels == 3)
                            {
                                int si = pi * 3;
                                if (si + 2 < pixels.Length) { r = pixels[si]; g = pixels[si + 1]; b = pixels[si + 2]; }
                            }
                            else if (channels == 1)
                            {
                                if (pi < pixels.Length) { r = g = b = pixels[pi]; }
                            }
                            else if (channels == 4)
                            {
                                int si = pi * 4;
                                if (si + 3 < pixels.Length)
                                {
                                    double c = pixels[si] / 255.0, m = pixels[si + 1] / 255.0, yy = pixels[si + 2] / 255.0, k = pixels[si + 3] / 255.0;
                                    r = (byte)(255 * (1 - c) * (1 - k));
                                    g = (byte)(255 * (1 - m) * (1 - k));
                                    b = (byte)(255 * (1 - yy) * (1 - k));
                                }
                            }
                            if (alpha != null && pi < alpha.Length)
                            {
                                double a = alpha[pi] / 255.0;
                                r = (byte)(r * a + 255 * (1 - a));
                                g = (byte)(g * a + 255 * (1 - a));
                                b = (byte)(b * a + 255 * (1 - a));
                            }
                            int di = dstRow + x * 3;
                            dst[di] = b; dst[di + 1] = g; dst[di + 2] = r;
                        }
                    }
                    Marshal.Copy(dst, 0, bd.Scan0, dst.Length);
                    bmp.UnlockBits(bd);

                    string fp = Path.Combine(outDir, baseName + ".png");
                    bmp.Save(fp, ImageFormat.Png);
                    return baseName + ".png";
                }
            }
            catch (Exception ex)
            {
                _warnings.Add("Img obj " + objNum + ": " + ex.Message);
                return null;
            }
        }

        public RawPdfData ExtractAll(string rawImgDir, bool extractImages, Action<int, int, string> progress = null)
        {
            Directory.CreateDirectory(rawImgDir);
            var res = new RawPdfData();

            if (_infoObj > 0)
            {
                string id = GetObjectDict(_infoObj);
                res.MetaTitle = ReadInfoField(id, "Title");
                res.MetaAuthor = ReadInfoField(id, "Author");
                res.MetaSubject = ReadInfoField(id, "Subject");
            }

            var pageObjs = GetAllPageObjects();
            res.PageCount = pageObjs.Count;

            for (int pi = 0; pi < pageObjs.Count; pi++)
            {
                int pageObj = pageObjs[pi].Item1;
                double pageW = pageObjs[pi].Item2;
                double pageH = pageObjs[pi].Item3;
                int pageNum = pi + 1;

                if (progress != null && (pi % 5 == 0 || pi == pageObjs.Count - 1))
                    progress(pageNum, pageObjs.Count, string.Format("Lendo página {0}/{1}...", pageNum, pageObjs.Count));

                var rp = new RawPage { PageNumber = pageNum, Width = pageW, Height = pageH };
                string pd = GetObjectDict(pageObj);

                string resDict = ResolveDictText(pd, "Resources");
                if (string.IsNullOrEmpty(resDict))
                {
                    var par = Regex.Match(pd, @"/Parent\s+(\d+)\s+\d+\s+R");
                    if (par.Success) resDict = ResolveDictText(GetObjectDict(int.Parse(par.Groups[1].Value)), "Resources");
                }

                var fonts = new Dictionary<string, FontInfo>();
                string fontDict = ResolveDictText(resDict, "Font");
                foreach (Match fm in Regex.Matches(fontDict, @"/([^\s/\[\]<>()]+)\s+(\d+)\s+\d+\s+R"))
                    fonts[fm.Groups[1].Value] = LoadFont(int.Parse(fm.Groups[2].Value));

                var xobjs = new Dictionary<string, int>();
                string xobjDict = ResolveDictText(resDict, "XObject");
                foreach (Match xm in Regex.Matches(xobjDict, @"/([^\s/\[\]<>()]+)\s+(\d+)\s+\d+\s+R"))
                    xobjs[xm.Groups[1].Value] = int.Parse(xm.Groups[2].Value);

                var contentBytesList = new List<byte[]>();
                var cSingle = Regex.Match(pd, @"/Contents\s+(\d+)\s+\d+\s+R");
                if (cSingle.Success)
                {
                    int cObj = int.Parse(cSingle.Groups[1].Value);
                    string cRaw = GetObjectRaw(cObj);
                    var cArrInd = Regex.Match(cRaw, @"obj\s*\[([^\]]+)\]");
                    if (cArrInd.Success)
                    {
                        foreach (Match cm in Regex.Matches(cArrInd.Groups[1].Value, @"(\d+)\s+\d+\s+R"))
                        {
                            var cb = GetStreamBytes(int.Parse(cm.Groups[1].Value));
                            if (cb != null) contentBytesList.Add(cb);
                        }
                    }
                    else
                    {
                        var cb = GetStreamBytes(cObj);
                        if (cb != null) contentBytesList.Add(cb);
                    }
                }
                else
                {
                    var cArr = Regex.Match(pd, @"/Contents\s*\[([^\]]+)\]");
                    if (cArr.Success)
                    {
                        foreach (Match cm in Regex.Matches(cArr.Groups[1].Value, @"(\d+)\s+\d+\s+R"))
                        {
                            var cb = GetStreamBytes(int.Parse(cm.Groups[1].Value));
                            if (cb != null) contentBytesList.Add(cb);
                        }
                    }
                }

                if (contentBytesList.Count > 0)
                {
                    byte[] allContent;
                    using (var ms = new MemoryStream())
                    {
                        foreach (var cb in contentBytesList) { ms.Write(cb, 0, cb.Length); ms.WriteByte((byte)'\n'); }
                        allContent = ms.ToArray();
                    }
                    int imgCount = 0;
                    ProcessContentStream(allContent, fonts, xobjs, new double[] { 1, 0, 0, 1, 0, 0 },
                        rp.Runs, rp.Images, rawImgDir, extractImages, pageNum, ref imgCount, 0);
                }

                res.Pages.Add(rp);
            }

            res.Warnings.AddRange(_warnings);
            return res;
        }

        private void ProcessContentStream(
            byte[] content, Dictionary<string, FontInfo> fonts, Dictionary<string, int> xobjs,
            double[] baseCtm, List<RawRun> runs, List<RawImage> imgs,
            string imgDir, bool extractImages, int pageNum, ref int imgCount, int depth)
        {
            if (depth > 6) return;
            var toks = TokenizeContent(content);
            var ops = new List<Tok>();
            var ctmStack = new Stack<double[]>();
            double[] ctm = (double[])baseCtm.Clone();
            double[] tm = new double[] { 1, 0, 0, 1, 0, 0 };
            double[] tlm = new double[] { 1, 0, 0, 1, 0, 0 };
            FontInfo curFont = null;
            double curFs = 12, leading = 0;

            foreach (var tok in toks)
            {
                if (tok.Type != "op") { ops.Add(tok); continue; }
                string op = tok.Val;

                try
                {
                    if (op == "q") ctmStack.Push((double[])ctm.Clone());
                    else if (op == "Q") { if (ctmStack.Count > 0) ctm = ctmStack.Pop(); }
                    else if (op == "cm" && ops.Count >= 6)
                    {
                        double[] m = new double[6];
                        for (int k = 0; k < 6; k++) m[k] = double.Parse(ops[ops.Count - 6 + k].Val, CultureInfo.InvariantCulture);
                        ctm = MatMul(m, ctm);
                    }
                    else if (op == "BT")
                    {
                        tm = new double[] { 1, 0, 0, 1, 0, 0 };
                        tlm = new double[] { 1, 0, 0, 1, 0, 0 };
                    }
                    else if (op == "Tf" && ops.Count >= 2)
                    {
                        string fn = ops[ops.Count - 2].Val;
                        curFs = double.Parse(ops[ops.Count - 1].Val, CultureInfo.InvariantCulture);
                        fonts.TryGetValue(fn, out curFont);
                    }
                    else if (op == "TL" && ops.Count >= 1)
                    {
                        leading = double.Parse(ops[ops.Count - 1].Val, CultureInfo.InvariantCulture);
                    }
                    else if (op == "Tm" && ops.Count >= 6)
                    {
                        for (int k = 0; k < 6; k++) tm[k] = double.Parse(ops[ops.Count - 6 + k].Val, CultureInfo.InvariantCulture);
                        tlm = (double[])tm.Clone();
                    }
                    else if ((op == "Td" || op == "TD") && ops.Count >= 2)
                    {
                        double tx = double.Parse(ops[ops.Count - 2].Val, CultureInfo.InvariantCulture);
                        double ty = double.Parse(ops[ops.Count - 1].Val, CultureInfo.InvariantCulture);
                        if (op == "TD") leading = -ty;
                        tlm = MatMul(new double[] { 1, 0, 0, 1, tx, ty }, tlm);
                        tm = (double[])tlm.Clone();
                    }
                    else if (op == "T*")
                    {
                        tlm = MatMul(new double[] { 1, 0, 0, 1, 0, -leading }, tlm);
                        tm = (double[])tlm.Clone();
                    }
                    else if ((op == "Tj" || op == "'") && ops.Count >= 1)
                    {
                        if (op == "'")
                        {
                            tlm = MatMul(new double[] { 1, 0, 0, 1, 0, -leading }, tlm);
                            tm = (double[])tlm.Clone();
                        }
                        if (ops[ops.Count - 1].Type == "str")
                            AddRun(runs, DecodePdfString(ops[ops.Count - 1].Bytes, curFont), tm, ctm, curFont, curFs);
                    }
                    else if (op == "\"" && ops.Count >= 3)
                    {
                        tlm = MatMul(new double[] { 1, 0, 0, 1, 0, -leading }, tlm);
                        tm = (double[])tlm.Clone();
                        if (ops[ops.Count - 1].Type == "str")
                            AddRun(runs, DecodePdfString(ops[ops.Count - 1].Bytes, curFont), tm, ctm, curFont, curFs);
                    }
                    else if (op == "TJ" && ops.Count >= 1 && ops[ops.Count - 1].Type == "arr")
                    {
                        var sb = new StringBuilder();
                        foreach (var item in ops[ops.Count - 1].Arr)
                        {
                            if (item.Type == "str") sb.Append(DecodePdfString(item.Bytes, curFont));
                            else if (item.Type == "num")
                            {
                                double adj = double.Parse(item.Val, CultureInfo.InvariantCulture);
                                if (adj < -240) sb.Append(" ");
                            }
                        }
                        AddRun(runs, sb.ToString(), tm, ctm, curFont, curFs);
                    }
                    else if (op == "Do" && ops.Count >= 1)
                    {
                        string xname = ops[ops.Count - 1].Val;
                        int xObj;
                        if (xobjs.TryGetValue(xname, out xObj))
                        {
                            string xd = GetObjectDict(xObj);
                            if (xd.Contains("/Image") && extractImages)
                            {
                                imgCount++;
                                int pw, ph;
                                string fn = SaveImageObject(xObj, imgDir, pageNum, imgCount, out pw, out ph);
                                if (fn != null)
                                {
                                    imgs.Add(new RawImage {
                                        FileName = fn, FilePath = Path.Combine(imgDir, fn),
                                        X = ctm[4], Y = ctm[5],
                                        W = Math.Sqrt(ctm[0] * ctm[0] + ctm[1] * ctm[1]),
                                        H = Math.Sqrt(ctm[2] * ctm[2] + ctm[3] * ctm[3]),
                                        PixelW = pw, PixelH = ph
                                    });
                                }
                            }
                            else if (xd.Contains("/Form"))
                            {
                                var fBytes = GetStreamBytes(xObj, true);
                                if (fBytes != null)
                                {
                                    string fRes = ResolveDictText(xd, "Resources");
                                    var fFonts = new Dictionary<string, FontInfo>(fonts);
                                    foreach (Match fm in Regex.Matches(ResolveDictText(fRes, "Font"), @"/([^\s/\[\]<>()]+)\s+(\d+)\s+\d+\s+R"))
                                        fFonts[fm.Groups[1].Value] = LoadFont(int.Parse(fm.Groups[2].Value));
                                    var fXobjs = new Dictionary<string, int>(xobjs);
                                    foreach (Match xm in Regex.Matches(ResolveDictText(fRes, "XObject"), @"/([^\s/\[\]<>()]+)\s+(\d+)\s+\d+\s+R"))
                                        fXobjs[xm.Groups[1].Value] = int.Parse(xm.Groups[2].Value);
                                    ProcessContentStream(fBytes, fFonts, fXobjs, ctm, runs, imgs, imgDir, extractImages, pageNum, ref imgCount, depth + 1);
                                }
                            }
                        }
                    }
                }
                catch { }
                ops.Clear();
            }
        }

        private static void AddRun(List<RawRun> runs, string txt, double[] tm, double[] ctm, FontInfo fi, double curFs)
        {
            if (string.IsNullOrEmpty(txt)) return;
            double[] trm = MatMul(tm, ctm);
            double effFs = Math.Abs(curFs) * Math.Sqrt(trm[0] * trm[0] + trm[1] * trm[1]);
            if (effFs < 0.5) effFs = Math.Abs(curFs);
            runs.Add(new RawRun {
                X = trm[4], Y = trm[5], FontSize = effFs,
                Bold = fi != null && fi.IsBold,
                Italic = fi != null && fi.IsItalic,
                Font = fi != null ? fi.BaseFont : "",
                Text = txt
            });
        }
    }
}
