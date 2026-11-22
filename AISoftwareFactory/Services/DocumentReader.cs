using System.IO;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;

namespace AISoftwareFactory.Services;

public static class DocumentReader
{
    public static bool JeObrazek(string cesta)
    {
        if (string.IsNullOrEmpty(cesta))
        {
            return false;
        }

        string pripona = Path.GetExtension(cesta).ToLowerInvariant();
        return pripona is ".png" or ".jpg" or ".jpeg" or ".bmp";
    }

    public static string NactiObsahSouboru(string cesta)
    {
        try
        {
            string ext = Path.GetExtension(cesta).ToLowerInvariant();
            if (ext == ".pdf")
            {
                return NactiTextZPdf(cesta);
            }

            if (ext == ".docx")
            {
                return NactiTextZDocx(cesta);
            }

            return File.ReadAllText(cesta, Encoding.UTF8);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string NactiTextZPdf(string cesta)
    {
        StringBuilder sb = new();
        using (PdfDocument pdf = PdfDocument.Open(cesta))
        {
            foreach (var page in pdf.GetPages())
            {
                sb.AppendLine(page.Text);
            }
        }

        return sb.ToString();
    }

    private static string NactiTextZDocx(string cesta)
    {
        StringBuilder sb = new();
        using (WordprocessingDocument wordDoc = WordprocessingDocument.Open(cesta, false))
        {
            Body? body = wordDoc.MainDocumentPart?.Document?.Body;
            if (body != null)
            {
                foreach (Paragraph para in body.Elements<Paragraph>())
                {
                    sb.AppendLine(para.InnerText);
                }
            }
        }

        return sb.ToString();
    }
}