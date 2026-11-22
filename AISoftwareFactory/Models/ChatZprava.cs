using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;

namespace AISoftwareFactory.Models;

public class ChatZprava : INotifyPropertyChanged
{
    public string Odesilatel { get; set; } = string.Empty;

    public bool JeUzivatel { get; set; }

    public HorizontalAlignment Zarovnani { get; set; }

    private string _text = string.Empty;
    public string Text
    {
        get => _text;
        set
        {
            _text = value;
            OnPropertyChanged();

            Bloky = MarkdownParser.RozdelNaBloky(_text);
        }
    }

    private List<ChatBlok> _bloky = [];
    public List<ChatBlok> Bloky
    {
        get => _bloky;
        set
        {
            _bloky = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}