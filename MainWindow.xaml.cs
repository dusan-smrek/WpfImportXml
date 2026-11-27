using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Xml.Linq;
using Microsoft.Win32;

namespace WpfImportXml;

public partial class MainWindow : Window
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private string _lastOpenedDirectory = AppContext.BaseDirectory;

    public ObservableCollection<ZaznamProdejeAutomobilu> SeznamProdanychAut { get; } = [];
    public ObservableCollection<SoucetZaModel> SoucetProdejnichCen { get; } = [];

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Vyberte soubor XML s údaji o prodeji automobilů.",
            Filter = "Soubory XML (*.xml)|*.xml|Všechny soubory (*.*)|*.*",
            InitialDirectory = _lastOpenedDirectory,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            _lastOpenedDirectory = Path.GetDirectoryName(dialog.FileName) ?? _lastOpenedDirectory;
            LoadFile(dialog.FileName);
        }
    }

    /// <summary>
    /// Nahrej vybrany XML soubor.
    /// </summary>
    /// <param name="path">Cesta k XML souboru.</param>
    /// <exception cref="FormatException">Chyba ve formatu.</exception>
    private void LoadFile(string path)
    {
        try
        {
            var document = XDocument.Load(path);
            var root = document.Root ?? throw new FormatException("Dokument XML neobsahuje kořenový element.");
            var sales = root.Elements("automobil").Select(ParseSale).ToList();

            SeznamProdanychAut.Clear();
            foreach (var sale in sales)
                SeznamProdanychAut.Add(sale);

            SoucetProdejnichCen.Clear();
            foreach (var total in sales
                         .Where(sale => sale.IsWeekend)
                         .GroupBy(sale => sale.Model, StringComparer.Ordinal)
                         .Select(group => new SoucetZaModel(
                             group.Key,
                             group.Sum(sale => sale.Cena),
                             group.Sum(sale => sale.Cena * (1m + sale.DanDPH / 100m))))
                         .OrderBy(total => total.Model, StringComparer.Ordinal))
            {
                SoucetProdejnichCen.Add(total);
            }

            FilePathText.Text = Path.GetFullPath(path);
            StatusText.Text = $"Načteno záznamů: {SeznamProdanychAut.Count}. Víkendových prodejů: {SeznamProdanychAut.Count(sale => sale.IsWeekend)}. Modelů: {SoucetProdejnichCen.Count}.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                          System.Xml.XmlException or FormatException or InvalidOperationException or
                                          OverflowException)
        {
            MessageBox.Show(this, $"Soubor XML se nepodařilo načíst.\n\n{exception.Message}", "Chyba při načítání XML",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Z nactenych dat vytvor polozky pro datovy grid.
    /// </summary>
    /// <param name="element"></param>
    /// <returns></returns>
    /// <exception cref="FormatException"></exception>
    private static ZaznamProdejeAutomobilu ParseSale(XElement element)
    {
        var modelName = RequiredValue(element, "model");
        if (!DateTime.TryParseExact(RequiredValue(element, "datumProdeje"), "yyyy-MM-dd", Invariant,
                DateTimeStyles.None, out var saleDate))
            throw new FormatException($"Neplatné datumProdeje u modelu „{modelName}“. Očekávaný formát je RRRR-MM-DD.");

        if (!decimal.TryParse(RequiredValue(element, "prodejniCena"), NumberStyles.Number, Invariant, out var price) || price < 0)
            throw new FormatException($"Neplatná prodejniCena u modelu „{modelName}“. Zadejte nezáporné číslo.");

        if (!decimal.TryParse(RequiredValue(element, "dph"), NumberStyles.Number, Invariant, out var vatRate) || vatRate < 0)
            throw new FormatException($"Neplatná hodnota dph u modelu „{modelName}“. Zadejte nezáporné procento.");

        return new ZaznamProdejeAutomobilu(modelName, saleDate, price, vatRate);
    }

    /// <summary>
    /// Kontrola pozadovane hodnoty.
    /// </summary>
    /// <param name="element"></param>
    /// <param name="name"></param>
    /// <returns>Text bez zbytecnych mezer.</returns>
    /// <exception cref="FormatException"></exception>
    private static string RequiredValue(XElement element, string name)
    {
        var value = (string?)element.Element(name)?.Value;
        if (string.IsNullOrWhiteSpace(value))
            throw new FormatException($"V záznamu o automobilu chybí hodnota „{name}“.");
        return value.Trim();
    }
}

/// <summary>
/// Struktura obsahuji data z prodeje automobilu.
/// </summary>
/// <param name="Model"></param>
/// <param name="DatumProdeje"></param>
/// <param name="Cena"></param>
/// <param name="DanDPH"></param>
public sealed record ZaznamProdejeAutomobilu(string Model, DateTime DatumProdeje, decimal Cena, decimal DanDPH)
{
    public bool IsWeekend => DatumProdeje.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    public string DayName => DatumProdeje.ToString("dddd", CultureInfo.CurrentCulture);
}

/// <summary>
/// Struktura obsahujici soucet prodejnich cen za urcity model.
/// </summary>
/// <param name="Model"></param>
/// <param name="SoucetBezDPH"></param>
/// <param name="SoucetVcetneDPH"></param>
public sealed record SoucetZaModel(string Model, decimal SoucetBezDPH, decimal SoucetVcetneDPH);
