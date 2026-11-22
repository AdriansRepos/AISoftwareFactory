namespace AISoftwareFactory.Models;

public class TextChunk
{
    public string NázevSouboru { get; set; } = string.Empty;

    public string Obsah { get; set; } = string.Empty;

    public float[] Vektor { get; set; } = [];

    public DateTime DatumZmeny { get; set; }
}