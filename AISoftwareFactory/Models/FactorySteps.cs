
namespace AISoftwareFactory.Models;

public class FactorySteps
{
    public int Poradi { get; set; }

    public string CilovySoubor { get; set; } = string.Empty;

    public string Akce { get; set; } = string.Empty;

    public string Popis { get; set; } = string.Empty;

    public string? NavrzenyObsah { get; set; }

    public bool JeDokonceno { get; set; }
}