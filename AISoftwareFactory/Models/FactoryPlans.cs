
namespace AISoftwareFactory.Models;

public class FactoryPlans
{
    public string Zadani { get; set; } = string.Empty;

    public string ShrnutiAnalyzy { get; set; } = string.Empty;

    public List<FactorySteps> Kroky { get; set; } = [];

    public string? PoznamkyZKontroly { get; set; }
}