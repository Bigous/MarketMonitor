using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace BCJ.B3;

public sealed record B3GapReference(DateOnly Session, string Contract, decimal Settlement, decimal IbovClose)
{
    public decimal Gap => Settlement - IbovClose;

    public static B3GapReference Read(IEnumerable<(string Name, Stream Content)> files, string contract)
    {
        if (!Regex.IsMatch(contract, @"^WIN[GJMQVZ][0-9]{2}$"))
            throw new InvalidDataException("O vencimento da cotação WIN não foi identificado.");
        var adjustments = new List<(DateOnly Date, string Ticker, decimal Price)>();
        var closes = new List<(DateOnly Date, decimal Price)>();
        foreach (var (name, content) in files)
        {
            foreach (var document in ReadDocuments(name, content, 0))
            {
                foreach (var row in document.Descendants().Where(node => node.Name.LocalName == "PricRpt"))
                {
                    var ticker = Field(Child(row, "SctyId"), "TckrSymb");
                    if ((ticker == contract || ticker == "IND" + contract[3..])
                        && TryDate(row, out var date)
                        && TryPrice(Field(Child(row, "FinInstrmAttrbts"), "AdjstdQt"), out var price))
                        adjustments.Add((date, ticker, price));
                }

                foreach (var report in document.Descendants().Where(node => node.Name.LocalName is "IndxRpt" or "IndexRpt"))
                {
                    if (!TryDate(report, out var date))
                        continue;
                    foreach (var row in report.Elements().Where(node => node.Name.LocalName == "IndxInf"))
                    {
                        var security = Child(row, "SctyInf");
                        if (Field(Child(security, "SctyId"), "TckrSymb") == "IBOV" &&
                            TryPrice(Field(security, "ClsgPric") ?? Field(security, "ClsngPric"), out var price))
                            closes.Add((date, price));
                    }
                }
            }
        }

        if (adjustments.Count == 0)
            throw new InvalidDataException($"Preço de ajuste de {contract} ausente no boletim de derivativos.");
        if (closes.Count == 0)
            throw new InvalidDataException("Fechamento do IBOV ausente no arquivo de índices.");

        var dateToUse = adjustments.Max(row => row.Date);
        var prices = adjustments.Where(row => row.Date == dateToUse).Select(row => row.Price).Distinct().ToArray();
        var closingPrices = closes.Where(row => row.Date == dateToUse).Select(row => row.Price).Distinct().ToArray();
        if (prices.Length != 1 || closingPrices.Length != 1)
            throw new InvalidDataException("Selecione boletins da mesma sessão, com valores únicos de ajuste e fechamento.");
        return new(dateToUse, contract, prices[0], closingPrices[0]);
    }

    private static IEnumerable<XDocument> ReadDocuments(string name, Stream content, int depth)
    {
        if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            using var reader = XmlReader.Create(content, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 100_000_000,
            });
            yield return XDocument.Load(reader);
        }
        else if (depth < 3 && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
            foreach (var entry in archive.Entries)
            {
                if (entry.Length == 0 || entry.Length > 100_000_000)
                    continue;
                using var stream = entry.Open();
                foreach (var document in ReadDocuments(entry.Name, stream, depth + 1))
                    yield return document;
            }
        }
    }

    private static XElement? Child(XElement? parent, string name) =>
        parent?.Elements().FirstOrDefault(node => node.Name.LocalName == name);

    private static string? Field(XElement? parent, string name) => Child(parent, name)?.Value.Trim();

    private static bool TryDate(XElement row, out DateOnly date) =>
        DateOnly.TryParseExact(Field(Child(row, "TradDt"), "Dt"), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static bool TryPrice(string? text, out decimal price) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out price) && price > 0;
}
