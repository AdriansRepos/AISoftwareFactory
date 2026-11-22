
namespace AISoftwareFactory.Models;

public class WorkspaceInfo
{
    public string KorenovaCesta { get; set; } = string.Empty;

    public string NazevProjektu { get; set; } = string.Empty;

    public List<string> RelativniCestySouboru { get; set; } = [];

    public string? ObsahEditorConfig { get; set; }

    public bool JePlatny => !string.IsNullOrWhiteSpace(KorenovaCesta);
}