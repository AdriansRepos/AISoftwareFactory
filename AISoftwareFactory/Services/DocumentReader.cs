using System.IO;
using System.Text;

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
        if (string.IsNullOrWhiteSpace(cesta) || JeObrazek(cesta))
        {
            return string.Empty;
        }

        try
        {
            return File.ReadAllText(cesta, Encoding.UTF8);
        }
        catch
        {
            return string.Empty;
        }
    }
}