using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AISoftwareFactory.Models;
using AISoftwareFactory.Services;
using Microsoft.Win32;

namespace AISoftwareFactory
{
    public partial class MainWindow : Window
    {
        private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(5) };

        private const string ModelSef = "qwen2.5:7b";
        private const string ModelKoder = "qwen2.5-coder:7b";
        private const string ModelVizual = "llava:latest";

        public ObservableCollection<ChatZprava> ChatZpravy { get; } = [];
        public ObservableCollection<KrokPlanuPolozka> PolozkyPlanu { get; } = [];

        private readonly WorkspaceService _workspaceService = new();
        private readonly FactoryOrchestrator _tovarniOrchestrator = new();
        private readonly List<OllamaMessage> _historieKonverzace = [];

        private WorkspaceInfo? _aktualniWorkspace;
        private FactoryPlans? _aktualniPlan;
        private string? _vybranySouborCesta;

        [DllImport("dwmapi.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void DwmSetWindowAttribute(nint hwnd, int attribute, ref int pvAttribute, int cbAttribute);

        public MainWindow()
        {
            InitializeComponent();
            ItemsChat.ItemsSource = ChatZpravy;
            LstKrokyPlanu.ItemsSource = PolozkyPlanu;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (CboRezim.SelectedItem is ComboBoxItem vybrana)
            {
                NastavTmaveGlifyListy(vybrana.Tag?.ToString() == "Tmavy");
            }
        }

        private void NastavTmaveGlifyListy(bool tmavyRezim)
        {
            nint handle = new WindowInteropHelper(this).Handle;
            if (handle != nint.Zero)
            {
                int useImmersiveDarkMode = tmavyRezim ? 1 : 0;
                DwmSetWindowAttribute(handle, 20, ref useImmersiveDarkMode, sizeof(int));
            }
        }

        #region --- PRACOVNÍ PROSTOR A TOVÁRNÍ CYKLUS ---

        private void BtnVybratPracovniProstor_Click(object sender, RoutedEventArgs e)
        {
            OpenFolderDialog dialog = new()
            {
                Title = "Vyberte kořenovou složku projektu"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    _aktualniWorkspace = WorkspaceService.NactiPracovniProstor(dialog.FolderName);
                    _aktualniPlan = null;
                    PolozkyPlanu.Clear();

                    TxtPracovniProstor.Text = $"{_aktualniWorkspace.NazevProjektu} ({_aktualniWorkspace.RelativniCestySouboru.Count} souborů)\n{_aktualniWorkspace.KorenovaCesta}";
                    TxtEditorConfigStav.Text = string.IsNullOrWhiteSpace(_aktualniWorkspace.ObsahEditorConfig)
                        ? ".editorconfig: nenalezen"
                        : ".editorconfig: načten a aktivní";

                    PridejZpravuDoOkna("Továrna", $"Načten pracovní prostor **{_aktualniWorkspace.NazevProjektu}** (`{_aktualniWorkspace.KorenovaCesta}`). Nalezeno souborů: {_aktualniWorkspace.RelativniCestySouboru.Count}.", jeUzivatel: false);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Nepodařilo se načíst pracovní prostor: {ex.Message}", "Chyba", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private async void BtnVytvoritPlan_Click(object sender, RoutedEventArgs e)
        {
            if (_aktualniWorkspace == null || !_aktualniWorkspace.JePlatny)
            {
                MessageBox.Show("Nejprve načtěte platný pracovní prostor projektu.", "Chybí pracovní prostor", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string zadani = TxtDotaz.Text.Trim();
            if (string.IsNullOrWhiteSpace(zadani))
            {
                MessageBox.Show("Zadejte prosím do textového pole zadání, co má továrna analyzovat a naplánovat.", "Chybí zadání", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            NastavTovarnuAktivni(false);
            ChatZprava bublina = VytvorStreamBublinu("Továrna (Plán):");

            try
            {
                FactoryPlans plan = await FactoryOrchestrator.VytvorPlanAsync(
                    Client,
                    ModelSef,
                    _aktualniWorkspace,
                    zadani,
                    chunk => Dispatcher.Invoke(() =>
                    {
                        bublina.Text += chunk;
                        ScrollChat.ScrollToBottom();
                    })
                );

                _aktualniPlan = plan;
                PolozkyPlanu.Clear();
                foreach (FactorySteps krok in plan.Kroky)
                {
                    PolozkyPlanu.Add(new KrokPlanuPolozka(krok));
                }

                if (PolozkyPlanu.Count > 0)
                {
                    LstKrokyPlanu.SelectedIndex = 0;
                }

                PridejZpravuDoOkna(
                    "Továrna (Shrnutí plánu)",
                    $"**Analýza:** {plan.ShrnutiAnalyzy}\n\nPočet kroků v plánu: **{plan.Kroky.Count}**",
                    jeUzivatel: false
                );
            }
            catch (Exception ex)
            {
                bublina.Text += $"\nChyba při tvorbě plánu: {ex.Message}";
            }
            finally
            {
                NastavTovarnuAktivni(true);
            }
        }

        private async void BtnGenerovatKrok_Click(object sender, RoutedEventArgs e)
        {
            FactorySteps? krok = ZiskejVybranyKrok();
            if (krok == null || _aktualniWorkspace == null || !_aktualniWorkspace.JePlatny)
            {
                MessageBox.Show("Vyberte krok plánu a mějte načtený pracovní prostor.", "Chybí krok nebo projekt", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            NastavTovarnuAktivni(false);
            ChatZprava bublina = VytvorStreamBublinu($"Továrna ({krok.CilovySoubor}):");

            try
            {
                string navrzenyKod = await FactoryOrchestrator.VygenerujObsahSouboruAsync(
                    Client,
                    ModelKoder,
                    _aktualniWorkspace,
                    _workspaceService,
                    krok,
                    chunk => Dispatcher.Invoke(() =>
                    {
                        bublina.Text += chunk;
                        ScrollChat.ScrollToBottom();
                    })
                );

                bublina.Text = $"Navržený obsah pro `{krok.CilovySoubor}` ({krok.Akce}):\n\n```\n{navrzenyKod}\n```";
                ObnovSeznamKroku();
            }
            catch (Exception ex)
            {
                bublina.Text += $"\nChyba při generování souboru: {ex.Message}";
            }
            finally
            {
                NastavTovarnuAktivni(true);
            }
        }

        private async void BtnKontrolovatKrok_Click(object sender, RoutedEventArgs e)
        {
            FactorySteps? krok = ZiskejVybranyKrok();
            if (krok == null || _aktualniWorkspace == null || _aktualniPlan == null)
            {
                MessageBox.Show("Vyberte krok s již vygenerovaným obsahem ke kontrole.", "Chybí data ke kontrole", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(krok.NavrzenyObsah))
            {
                MessageBox.Show("Nejprve vygenerujte obsah pro vybraný krok.", "Chybí návrh kódu", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            NastavTovarnuAktivni(false);
            ChatZprava bublina = VytvorStreamBublinu($"Kontrola ({krok.CilovySoubor}):");

            try
            {
                await FactoryOrchestrator.ZkontrolujKrokAsync(
                    Client,
                    ModelSef,
                    _aktualniWorkspace,
                    _aktualniPlan,
                    krok,
                    chunk => Dispatcher.Invoke(() =>
                    {
                        bublina.Text += chunk;
                        ScrollChat.ScrollToBottom();
                    })
                );
            }
            catch (Exception ex)
            {
                bublina.Text += $"\nChyba při kontrole kódu: {ex.Message}";
            }
            finally
            {
                NastavTovarnuAktivni(true);
            }
        }

        private void BtnUlozitZmenyKroku_Click(object sender, RoutedEventArgs e)
        {
            FactorySteps? krok = ZiskejVybranyKrok();
            if (krok == null || _aktualniWorkspace == null || !_aktualniWorkspace.JePlatny)
            {
                MessageBox.Show("Vyberte krok, jehož změny chcete uložit.", "Chybí krok", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(krok.NavrzenyObsah))
            {
                MessageBox.Show("Vybraný krok zatím nemá žádný vygenerovaný obsah k uložení.", "Není co uložit", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                string zalohaCesta = WorkspaceService.UlozSouborBezpecne(_aktualniWorkspace, krok.CilovySoubor, krok.NavrzenyObsah);
                krok.JeDokonceno = true;
                ObnovSeznamKroku();

                string zprava = string.IsNullOrWhiteSpace(zalohaCesta)
                    ? $"Uložen nový soubor `{krok.CilovySoubor}`."
                    : $"Uložen soubor `{krok.CilovySoubor}`.\nZáloha: `{zalohaCesta}`";

                PridejZpravuDoOkna("Továrna (Uloženo)", zprava, jeUzivatel: false);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Chyba při ukládání souboru: {ex.Message}", "Chyba uložení", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private FactorySteps? ZiskejVybranyKrok()
        {
            return LstKrokyPlanu.SelectedItem is KrokPlanuPolozka polozka ? polozka.Krok : null;
        }

        private void ObnovSeznamKroku()
        {
            int vybranyIndex = LstKrokyPlanu.SelectedIndex;
            if (_aktualniPlan == null)
            {
                PolozkyPlanu.Clear();
                return;
            }

            PolozkyPlanu.Clear();
            foreach (FactorySteps krok in _aktualniPlan.Kroky)
            {
                PolozkyPlanu.Add(new KrokPlanuPolozka(krok));
            }

            if (vybranyIndex >= 0 && vybranyIndex < PolozkyPlanu.Count)
            {
                LstKrokyPlanu.SelectedIndex = vybranyIndex;
            }
        }

        private void NastavTovarnuAktivni(bool aktivni)
        {
            BtnVybratPracovniProstor.IsEnabled = aktivni;
            BtnVytvoritPlan.IsEnabled = aktivni;
            BtnGenerovatKrok.IsEnabled = aktivni;
            BtnKontrolovatKrok.IsEnabled = aktivni;
            BtnUlozitZmenyKroku.IsEnabled = aktivni;
            BtnOdeslat.IsEnabled = aktivni;
        }

        #endregion

        #region --- VZHLED ---

        private void CboRezim_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CboRezim.SelectedItem is not ComboBoxItem vybrana)
            {
                return;
            }

            bool jeTmavy = vybrana.Tag?.ToString() == "Tmavy";
            string nazevSouboru = jeTmavy ? "TmavyMod.xaml" : "SvetlyMod.xaml";

            try
            {
                ResourceDictionary novySlovnik = new()
                {
                    Source = new Uri($"pack://application:,,,/Themes/{nazevSouboru}", UriKind.Absolute)
                };

                ResourceDictionary? stareTema = Application.Current.Resources.MergedDictionaries
                    .FirstOrDefault(d => d.Source != null &&
                        (d.Source.OriginalString.Contains("SvetlyMod.xaml", StringComparison.OrdinalIgnoreCase) ||
                         d.Source.OriginalString.Contains("TmavyMod.xaml", StringComparison.OrdinalIgnoreCase)));

                if (stareTema != null)
                {
                    Application.Current.Resources.MergedDictionaries.Remove(stareTema);
                }

                Application.Current.Resources.MergedDictionaries.Add(novySlovnik);
                NastavTmaveGlifyListy(jeTmavy);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Chyba při změně tématu: {ex.Message}", "Chyba", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region --- PRÁCE SE SOUBORY A ODESÍLÁNÍ DOTAZŮ ---

        private void BtnVybratSoubor_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog openFileDialog = new()
            {
                Filter = "Obrázky (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|Všechny soubory (*.*)|*.*"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                _vybranySouborCesta = openFileDialog.FileName;
                TxtVybranySoubor.Text = Path.GetFileName(_vybranySouborCesta);
                BtnOdebratSoubor.Visibility = Visibility.Visible;
            }
        }

        private void BtnOdebratSoubor_Click(object sender, RoutedEventArgs e)
        {
            _vybranySouborCesta = null;
            TxtVybranySoubor.Text = "Žádný soubor nevybrán";
            BtnOdebratSoubor.Visibility = Visibility.Collapsed;
        }

        private void BtnKopirovatKod_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string kod)
            {
                Clipboard.SetText(kod);

                if (btn.Content is TextBlock txtIkona)
                {
                    txtIkona.Text = "\uE73E";
                    txtIkona.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"));
                }

                DispatcherTimer timer = new()
                {
                    Interval = TimeSpan.FromSeconds(2)
                };

                timer.Tick += (s, args) =>
                {
                    if (btn.Content is TextBlock txtReset)
                    {
                        txtReset.Text = "\uE8C8";
                        txtReset.Foreground = Brushes.White;
                    }

                    timer.Stop();
                };

                timer.Start();
            }
        }

        private async void BtnOdeslat_Click(object sender, RoutedEventArgs e) => await OdeslatDotaz();

        private async void TxtDotaz_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                if (Keyboard.Modifiers == ModifierKeys.Shift)
                {
                    return;
                }

                e.Handled = true;
                await OdeslatDotaz();
            }
        }

        private async Task OdeslatDotaz()
        {
            string dotaz = TxtDotaz.Text.Trim();
            if (string.IsNullOrEmpty(dotaz))
            {
                return;
            }

            string pouzityModel = ModelSef;
            StringBuilder kontextBuilder = new();
            List<string>? obrazkyBase64 = null;

            if (!string.IsNullOrEmpty(_vybranySouborCesta) && File.Exists(_vybranySouborCesta))
            {
                if (DocumentReader.JeObrazek(_vybranySouborCesta))
                {
                    byte[] bytes = File.ReadAllBytes(_vybranySouborCesta);
                    obrazkyBase64 = [Convert.ToBase64String(bytes)];
                    pouzityModel = ModelVizual;
                }
                else
                {
                    string obsah = DocumentReader.NactiObsahSouboru(_vybranySouborCesta);
                    if (!string.IsNullOrWhiteSpace(obsah))
                    {
                        kontextBuilder.AppendLine($"📄 [Připojený soubor {Path.GetFileName(_vybranySouborCesta)}]:\n{obsah}\n");
                    }
                }
            }

            string finalniObsah = kontextBuilder.Length > 0
                ? $"{kontextBuilder}\n[Dotaz uživatele]:\n{dotaz}"
                : dotaz;

            PridejZpravuDoOkna("Vy:", dotaz, jeUzivatel: true);
            ChatZprava bublinaOdpovedi = VytvorStreamBublinu("AI:");

            _historieKonverzace.Add(new OllamaMessage
            {
                Role = "user",
                Content = finalniObsah,
                Images = obrazkyBase64
            });

            BtnOdeslat.IsEnabled = false;
            TxtDotaz.Text = string.Empty;

            try
            {
                StringBuilder celaOdpoved = new();
                await OllamaClient.PosliDotazStreamovaneAsync(
                    Client,
                    pouzityModel,
                    _historieKonverzace,
                    chunk => Dispatcher.Invoke(() =>
                    {
                        celaOdpoved.Append(chunk);
                        bublinaOdpovedi.Text += chunk;
                        ScrollChat.ScrollToBottom();
                    }),
                    mameRagKontext: false
                );

                _historieKonverzace.Add(new OllamaMessage { Role = "assistant", Content = celaOdpoved.ToString() });
            }
            catch (Exception ex)
            {
                bublinaOdpovedi.Text += $"\nChyba: {ex.Message}";
                ItemsChat.Items.Refresh();
            }
            finally
            {
                BtnOdeslat.IsEnabled = true;
            }
        }

        private void PridejZpravuDoOkna(string odesilatel, string text, bool jeUzivatel)
        {
            ChatZpravy.Add(new ChatZprava
            {
                Odesilatel = odesilatel,
                Text = text,
                JeUzivatel = jeUzivatel,
                Zarovnani = jeUzivatel ? HorizontalAlignment.Right : HorizontalAlignment.Left
            });
            ScrollChat.ScrollToBottom();
        }

        private ChatZprava VytvorStreamBublinu(string odesilatel)
        {
            ChatZprava bublina = new()
            {
                Odesilatel = odesilatel,
                Text = string.Empty,
                JeUzivatel = false,
                Zarovnani = HorizontalAlignment.Left
            };
            ChatZpravy.Add(bublina);
            return bublina;
        }

        #endregion

        public sealed class KrokPlanuPolozka(FactorySteps krok)
        {
            public FactorySteps Krok { get; } = krok;

            public string PopisKroku
            {
                get
                {
                    string stav = Krok.JeDokonceno
                        ? "[ULOŽENO]"
                        : !string.IsNullOrWhiteSpace(Krok.NavrzenyObsah)
                            ? "[NÁVRH]"
                            : "[ČEKÁ]";
                    return $"{stav} {Krok.Poradi}. {Krok.CilovySoubor} ({Krok.Akce})";
                }
            }
        }
    }
}