namespace AISoftwareFactory.Models;

public abstract class ChatBlok
{
}

public class TextBlok : ChatBlok
{
    public string Obsah { get; set; } = string.Empty;
}

public class KodBlok : ChatBlok
{
    public string Jazyk { get; set; } = "code";

    public string Obsah { get; set; } = string.Empty;
}

public static class MarkdownParser
{
    private static readonly string[] OddelovaceKodu = ["```"];

    public static List<ChatBlok> RozdelNaBloky(string text)
    {
        List<ChatBlok> bloky = [];
        if (string.IsNullOrEmpty(text))
        {
            return bloky;
        }

        string[] casti = text.Split(OddelovaceKodu, StringSplitOptions.None);

        for (int i = 0; i < casti.Length; i++)
        {
            if (i % 2 == 0)
            {
                if (!string.IsNullOrEmpty(casti[i]))
                {
                    bloky.Add(new TextBlok { Obsah = casti[i] });
                }
            }
            else
            {
                int radekIndex = casti[i].IndexOf('\n');
                string jazyk = "code";
                string kod = casti[i];

                if (radekIndex > 0)
                {
                    jazyk = casti[i][..radekIndex].Trim();
                    kod = casti[i][(radekIndex + 1)..];
                }

                bloky.Add(new KodBlok
                {
                    Jazyk = string.IsNullOrWhiteSpace(jazyk) ? "code" : jazyk,
                    Obsah = kod.TrimEnd()
                });
            }
        }

        return bloky;
    }
}