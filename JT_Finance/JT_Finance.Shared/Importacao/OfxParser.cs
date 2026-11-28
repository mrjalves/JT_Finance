using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace JT_Finance.Shared.Importacao;

public interface IExtratoParser
{
    string Nome { get; }
    bool PodeProcessar(string nomeArquivo);
    ResultadoParse Processar(Stream conteudo);
}

/// <summary>
/// Parser tolerante de OFX 1.x (SGML, tags sem fechamento) e 2.x (XML).
/// Não usa XmlReader, portanto não é vulnerável a XXE.
/// </summary>
public sealed class OfxParser : IExtratoParser
{
    private static readonly Regex Bloco = new(@"<STMTTRN>(.*?)(?=</STMTTRN>|<STMTTRN>|</BANKTRANLIST>|$)",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public string Nome => "OFX";
    public bool PodeProcessar(string nomeArquivo) =>
        nomeArquivo.EndsWith(".ofx", StringComparison.OrdinalIgnoreCase) ||
        nomeArquivo.EndsWith(".qfx", StringComparison.OrdinalIgnoreCase);

    public ResultadoParse Processar(Stream conteudo)
    {
        var resultado = new ResultadoParse();
        var texto = LerTexto(conteudo);

        foreach (Match m in Bloco.Matches(texto))
        {
            var corpo = m.Groups[1].Value;
            var dataStr = Tag(corpo, "DTPOSTED");
            var valorStr = Tag(corpo, "TRNAMT");

            if (!TentarData(dataStr, out var data) || !TentarValor(valorStr, out var valor))
            {
                resultado.Avisos.Add($"Transação OFX ignorada (data/valor inválidos): FITID={Tag(corpo, "FITID")}");
                continue;
            }

            var memo = Tag(corpo, "MEMO");
            var nome = Tag(corpo, "NAME");
            var descricao = string.IsNullOrWhiteSpace(memo) ? nome : memo;

            resultado.Transacoes.Add(new TransacaoImportada
            {
                Data = data,
                Valor = valor,
                Descricao = (descricao ?? string.Empty).Trim(),
                IdExterno = string.IsNullOrWhiteSpace(Tag(corpo, "FITID")) ? null : Tag(corpo, "FITID")!.Trim(),
                Origem = OrigemTransacao.Ofx
            });
        }

        if (resultado.Transacoes.Count == 0)
            resultado.Avisos.Add("Nenhuma transação encontrada no arquivo OFX.");
        return resultado;
    }

    private static string LerTexto(Stream s)
    {
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        var bytes = ms.ToArray();
        var cabecalho = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 600));
        // OFX 1.x costuma declarar CHARSET:1252; assumimos Latin1 nesse caso.
        if (cabecalho.Contains("1252") || cabecalho.Contains("CHARSET:NONE", StringComparison.OrdinalIgnoreCase))
            return Encoding.Latin1.GetString(bytes);
        var utf8 = new UTF8Encoding(false, false).GetString(bytes);
        return utf8.Contains('\uFFFD') ? Encoding.Latin1.GetString(bytes) : utf8;
    }

    private static string? Tag(string bloco, string tag)
    {
        var m = Regex.Match(bloco, $@"<{tag}>\s*([^<\r\n]*)", RegexOptions.IgnoreCase);
        return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value.Trim()) : null;
    }

    private static bool TentarData(string? s, out DateTime data)
    {
        data = default;
        if (string.IsNullOrWhiteSpace(s) || s.Length < 8) return false;
        return DateTime.TryParseExact(s[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out data);
    }

    private static bool TentarValor(string? s, out decimal valor)
    {
        valor = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        // OFX usa ponto decimal, mas alguns bancos brasileiros enviam vírgula.
        var normalizado = s.Contains(',') && !s.Contains('.') ? s.Replace(',', '.') : s.Replace(",", "");
        return decimal.TryParse(normalizado, NumberStyles.Float, CultureInfo.InvariantCulture, out valor);
    }
}

