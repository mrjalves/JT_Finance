using System.Globalization;
using System.Text;

namespace JT_Finance.Shared.Importacao;

/// <summary>Mapeamento de colunas para CSV (índice base 0). Pode ser salvo como perfil por banco.</summary>
public sealed class PerfilCsv
{
    public char Separador { get; set; } = ';';
    public bool TemCabecalho { get; set; } = true;
    public int ColunaData { get; set; } = 0;
    public int ColunaDescricao { get; set; } = 1;
    public int ColunaValor { get; set; } = 2;
    public string FormatoData { get; set; } = "dd/MM/yyyy";
    /// <summary>true = decimais pt-BR (1.234,56); false = invariante (1,234.56).</summary>
    public bool DecimalPtBr { get; set; } = true;
    /// <summary>Quando o banco exporta despesas como positivas (ex.: fatura de cartão), inverte o sinal.</summary>
    public bool InverterSinal { get; set; }
}

public sealed class CsvExtratoParser : IExtratoParser
{
    private readonly PerfilCsv _perfil;
    public CsvExtratoParser(PerfilCsv? perfil = null) => _perfil = perfil ?? new PerfilCsv();

    public string Nome => "CSV";
    public bool PodeProcessar(string nomeArquivo) => nomeArquivo.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);

    /// <summary>Detecta o separador mais provável olhando a primeira linha.</summary>
    public static char DetectarSeparador(string primeiraLinha)
    {
        char[] candidatos = { ';', ',', '\t' };
        return candidatos.OrderByDescending(c => primeiraLinha.Count(x => x == c)).First();
    }

    public ResultadoParse Processar(Stream conteudo)
    {
        var resultado = new ResultadoParse();
        using var reader = new StreamReader(conteudo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var numero = 0;
        string? linha;
        while ((linha = reader.ReadLine()) != null)
        {
            numero++;
            if (string.IsNullOrWhiteSpace(linha)) continue;
            if (numero == 1 && _perfil.TemCabecalho) continue;

            var campos = Dividir(linha, _perfil.Separador);
            var maxCol = Math.Max(_perfil.ColunaData, Math.Max(_perfil.ColunaDescricao, _perfil.ColunaValor));
            if (campos.Count <= maxCol)
            {
                resultado.Avisos.Add($"Linha {numero} ignorada: colunas insuficientes.");
                continue;
            }

            if (!DateTime.TryParseExact(campos[_perfil.ColunaData].Trim(), _perfil.FormatoData,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
            {
                resultado.Avisos.Add($"Linha {numero} ignorada: data inválida.");
                continue;
            }

            if (!TentarValor(campos[_perfil.ColunaValor], out var valor))
            {
                resultado.Avisos.Add($"Linha {numero} ignorada: valor inválido.");
                continue;
            }

            if (_perfil.InverterSinal) valor = -valor;

            resultado.Transacoes.Add(new TransacaoImportada
            {
                Data = data,
                Valor = valor,
                Descricao = campos[_perfil.ColunaDescricao].Trim(),
                Origem = OrigemTransacao.Csv
            });
        }
        return resultado;
    }

    private bool TentarValor(string bruto, out decimal valor)
    {
        var s = bruto.Trim().Replace("R$", "").Replace(" ", "");
        if (s.StartsWith('(') && s.EndsWith(')')) s = "-" + s[1..^1];
        var cultura = _perfil.DecimalPtBr ? new CultureInfo("pt-BR") : CultureInfo.InvariantCulture;
        return decimal.TryParse(s, NumberStyles.Number | NumberStyles.AllowLeadingSign, cultura, out valor);
    }

    /// <summary>Divisão simples respeitando campos entre aspas.</summary>
    internal static List<string> Dividir(string linha, char sep)
    {
        var campos = new List<string>();
        var sb = new StringBuilder();
        var aspas = false;
        for (var i = 0; i < linha.Length; i++)
        {
            var c = linha[i];
            if (c == '"')
            {
                if (aspas && i + 1 < linha.Length && linha[i + 1] == '"') { sb.Append('"'); i++; }
                else aspas = !aspas;
            }
            else if (c == sep && !aspas) { campos.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        campos.Add(sb.ToString());
        return campos;
    }
}

