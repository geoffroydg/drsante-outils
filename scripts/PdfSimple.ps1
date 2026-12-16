# ===========================================================================
# Fabrication de PDF 100 % locale, sans navigateur ni logiciel externe :
#   - texte (txt, HPRIM, csv...) -> PDF lisible (police a chasse fixe, A4) ;
#   - images (jpg, png, gif, bmp, tif multipage) -> une page par image,
#     redressee selon l'orientation de l'appareil photo.
# Quasi instantane. Utilise par Convertir_en_pdf.ps1.
# ===========================================================================
if (-not ('DrSante.PdfSimple' -as [type])) {
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace DrSante {
public static class PdfSimple {
    static List<byte[]> objs;
    static readonly Encoding Ansi = Encoding.GetEncoding(1252);

    static byte[] Enc(string s) { return Ansi.GetBytes(s); }
    static int Add(byte[] b) { objs.Add(b); return objs.Count; }
    static int Add(string s) { return Add(Enc(s)); }

    static byte[] Flux(string dict, byte[] data) {
        MemoryStream ms = new MemoryStream();
        byte[] h = Enc("<< " + dict + " /Length " + data.Length + " >>\nstream\n");
        ms.Write(h, 0, h.Length);
        ms.Write(data, 0, data.Length);
        byte[] t = Enc("\nendstream");
        ms.Write(t, 0, t.Length);
        return ms.ToArray();
    }

    static void Debut() {
        objs = new List<byte[]>();
        Add("<< /Type /Catalog /Pages 2 0 R >>");
        Add("");   // Pages : rempli a la fin
    }

    static void Ecrire(string chemin, List<int> pages) {
        StringBuilder kids = new StringBuilder();
        foreach (int k in pages) kids.Append(k).Append(" 0 R ");
        objs[1] = Enc("<< /Type /Pages /Kids [" + kids.ToString().Trim() + "] /Count " + pages.Count + " >>");
        using (FileStream fs = new FileStream(chemin, FileMode.Create, FileAccess.Write)) {
            List<long> pos = new List<long>();
            byte[] entete = Enc("%PDF-1.4\n%âãÏÓ\n");
            fs.Write(entete, 0, entete.Length);
            for (int i = 0; i < objs.Count; i++) {
                pos.Add(fs.Position);
                byte[] a = Enc((i + 1) + " 0 obj\n");
                fs.Write(a, 0, a.Length);
                fs.Write(objs[i], 0, objs[i].Length);
                byte[] b = Enc("\nendobj\n");
                fs.Write(b, 0, b.Length);
            }
            long xref = fs.Position;
            StringBuilder x = new StringBuilder();
            x.Append("xref\n0 ").Append(objs.Count + 1).Append("\n0000000000 65535 f \n");
            foreach (long p in pos) x.Append(p.ToString("D10")).Append(" 00000 n \n");
            x.Append("trailer\n<< /Size ").Append(objs.Count + 1).Append(" /Root 1 0 R >>\nstartxref\n")
             .Append(xref).Append("\n%%EOF\n");
            byte[] fin = Enc(x.ToString());
            fs.Write(fin, 0, fin.Length);
        }
        objs = null;
    }

    // ---------------------------------------------------------------- Texte
    const int Colonnes = 95, LignesParPage = 68;

    static string Echapper(string s) {
        StringBuilder sb = new StringBuilder();
        foreach (char c in s) {
            if (c == '\\' || c == '(' || c == ')') { sb.Append('\\').Append(c); }
            else if (c < ' ') { sb.Append(' '); }
            else { sb.Append(c); }
        }
        return sb.ToString();
    }

    static List<string> Couper(string texte) {
        List<string> res = new List<string>();
        string t = texte.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\f", "\n");
        foreach (string brute in t.Split('\n')) {
            string l = brute.Replace("\t", "    ").TrimEnd();
            while (l.Length > Colonnes) {
                int coupe = l.LastIndexOf(' ', Colonnes);
                if (coupe < Colonnes / 2) coupe = Colonnes;
                res.Add(l.Substring(0, coupe));
                l = l.Substring(coupe).TrimStart();
            }
            res.Add(l);
        }
        while (res.Count > 1 && res[res.Count - 1].Length == 0) res.RemoveAt(res.Count - 1);
        return res;
    }

    public static int TexteVersPdf(string texte, string chemin) {
        Debut();
        int police = Add("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>");
        List<string> lignes = Couper(texte ?? "");
        List<int> pages = new List<int>();
        int nPages = Math.Max(1, (lignes.Count + LignesParPage - 1) / LignesParPage);
        for (int p = 0; p < nPages; p++) {
            StringBuilder sb = new StringBuilder("BT /F1 9 Tf 11 TL 40 800 Td\n");
            int fin = Math.Min(lignes.Count, (p + 1) * LignesParPage);
            for (int i = p * LignesParPage; i < fin; i++) sb.Append('(').Append(Echapper(lignes[i])).Append(") Tj T*\n");
            sb.Append("ET");
            int c = Add(Flux("", Enc(sb.ToString())));
            pages.Add(Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 "
                + police + " 0 R >> >> /Contents " + c + " 0 R >>"));
        }
        Ecrire(chemin, pages);
        return pages.Count;
    }

    // --------------------------------------------------------------- Images
    const int CoteMax = 2400;   // pixels : au-dela, reduit (lisible, PDF leger)

    static byte[] EnJpeg(Bitmap bmp) {
        ImageCodecInfo codec = null;
        foreach (ImageCodecInfo ci in ImageCodecInfo.GetImageEncoders()) if (ci.MimeType == "image/jpeg") codec = ci;
        EncoderParameters ps = new EncoderParameters(1);
        ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 88L);
        using (MemoryStream ms = new MemoryStream()) { bmp.Save(ms, codec, ps); return ms.ToArray(); }
    }

    static RotateFlipType Orientation(Image img) {
        try {
            foreach (PropertyItem pi in img.PropertyItems) {
                if (pi.Id != 0x0112 || pi.Value == null || pi.Value.Length < 2) continue;
                int o = pi.Value[0] | (pi.Value[1] << 8);
                if (o == 3) return RotateFlipType.Rotate180FlipNone;
                if (o == 6) return RotateFlipType.Rotate90FlipNone;
                if (o == 8) return RotateFlipType.Rotate270FlipNone;
            }
        } catch { }
        return RotateFlipType.RotateNoneFlipNone;
    }

    public static int ImageVersPdf(string image, string chemin) {
        Debut();
        List<int> pages = new List<int>();
        using (Image img = Image.FromFile(image)) {
            int nb = 1;
            FrameDimension fd = null;
            try {
                fd = new FrameDimension(img.FrameDimensionsList[0]);
                if (img.RawFormat.Guid == ImageFormat.Tiff.Guid) nb = img.GetFrameCount(fd);
            } catch { nb = 1; }
            RotateFlipType rot = Orientation(img);
            for (int f = 0; f < nb; f++) {
                if (nb > 1) img.SelectActiveFrame(fd, f);
                double r = Math.Min(1.0, (double)CoteMax / Math.Max(img.Width, img.Height));
                int w = Math.Max(1, (int)(img.Width * r)), h = Math.Max(1, (int)(img.Height * r));
                byte[] jpg;
                using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb)) {
                    using (Graphics g = Graphics.FromImage(bmp)) {
                        g.Clear(Color.White);
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(img, 0, 0, w, h);
                    }
                    if (rot != RotateFlipType.RotateNoneFlipNone) { bmp.RotateFlip(rot); w = bmp.Width; h = bmp.Height; }
                    jpg = EnJpeg(bmp);
                }
                int im = Add(Flux("/Type /XObject /Subtype /Image /Width " + w + " /Height " + h
                    + " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", jpg));
                bool paysage = w > h;
                int pw = paysage ? 842 : 595, ph = paysage ? 595 : 842;
                double m = 20, s = Math.Min((pw - 2 * m) / w, (ph - 2 * m) / h);
                double dw = w * s, dh = h * s;
                string cs = string.Format(CultureInfo.InvariantCulture, "q {0:0.##} 0 0 {1:0.##} {2:0.##} {3:0.##} cm /Im0 Do Q",
                    dw, dh, (pw - dw) / 2, (ph - dh) / 2);
                int c = Add(Flux("", Enc(cs)));
                pages.Add(Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + pw + " " + ph
                    + "] /Resources << /XObject << /Im0 " + im + " 0 R >> >> /Contents " + c + " 0 R >>"));
            }
        }
        Ecrire(chemin, pages);
        return pages.Count;
    }
}
}
'@
}

# Lit un fichier texte : UTF-16 (BOM), UTF-8 si valide, sinon Windows-1252
# (accents des anciens fichiers HPRIM).
function Read-TexteFichier([string]$Chemin) {
    $o = [IO.File]::ReadAllBytes($Chemin)
    if ($o.Length -ge 2 -and $o[0] -eq 0xFF -and $o[1] -eq 0xFE) { return [Text.Encoding]::Unicode.GetString($o, 2, $o.Length - 2) }
    if ($o.Length -ge 2 -and $o[0] -eq 0xFE -and $o[1] -eq 0xFF) { return [Text.Encoding]::BigEndianUnicode.GetString($o, 2, $o.Length - 2) }
    try   { $t = (New-Object Text.UTF8Encoding($false, $true)).GetString($o) }
    catch { $t = [Text.Encoding]::GetEncoding(1252).GetString($o) }
    return $t.TrimStart([char]0xFEFF)
}
