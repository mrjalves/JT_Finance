using System.Security.Cryptography;
using System.Text;

namespace JT_Finance.Shared.Importacao;

public enum OrigemTransacao
{
    Manual = 0,
    Ofx = 1,
    Csv = 2,
    Pdf = 3,
    OpenFinance = 4
}

/// <summary>
/// Modelo neutro de transação, independente da fonte (arquivo ou Open Finance).
/// Valor com sinal: negativo = saída (despesa), positivo = entrada (receita).
/// </summary>
public sealed class TransacaoImportada
{
    public DateTime Data { get; init; }
    public decimal Valor { get; init; }
    public string Descricao { get; init; } = string.Empty;
    /// <summary>ID fornecido pela fonte (ex.: FITID do OFX). Nulo quando não existe.</summary>
    public string? IdExterno { get; init; }
    public OrigemTransacao Origem { get; init; }

    public bool EhDespesa => Valor < 0;
    public decimal ValorAbsoluto => Math.Abs(Valor);

    /// <summary>Chave de deduplicação preenchida por <see cref="Deduplicador"/>.</summary>
    public string ChaveDedup { get; set; } = string.Empty;
    public bool Duplicada { get; set; }
    public string? CategoriaSugerida { get; set; }
}

public sealed class ResultadoParse
{
    public List<TransacaoImportada> Transacoes { get; } = new();
    public List<string> Avisos { get; } = new();
}

public static class TextoNormalizador
{
    /// <summary>Maiúsculas, sem acentos, sem pontuação e com espaços colapsados.</summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        var ultimoEspaco = true;
        foreach (var c in decomposto)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToUpperInvariant(c));
                ultimoEspaco = false;
            }
            else if (!ultimoEspaco)
            {
                sb.Append(' ');
                ultimoEspaco = true;
            }
        }
        return sb.ToString().Trim();
    }

    public static string Sha256(string texto) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));
}

