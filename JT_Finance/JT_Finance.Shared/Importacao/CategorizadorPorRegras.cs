namespace JT_Finance.Shared.Importacao;

public sealed record RegraCategorizacao(string Padrao, string Categoria);

/// <summary>
/// Etapa 1 da categorização: regras do usuário (contém texto normalizado) e histórico
/// (descrição normalizada já categorizada antes). A etapa 3 (IA) é aplicada só ao que sobrar.
/// </summary>
public sealed class CategorizadorPorRegras
{
    private readonly List<(string padrao, string categoria)> _regras;
    private readonly Dictionary<string, string> _historico;

    public CategorizadorPorRegras(IEnumerable<RegraCategorizacao> regras,
        IEnumerable<(string descricao, string categoria)>? historico = null)
    {
        _regras = regras
            .Select(r => (TextoNormalizador.Normalizar(r.Padrao), r.Categoria))
            .Where(r => r.Item1.Length > 0)
            .ToList();

        _historico = new Dictionary<string, string>();
        foreach (var (descricao, categoria) in historico ?? Enumerable.Empty<(string, string)>())
            _historico[TextoNormalizador.Normalizar(descricao)] = categoria;
    }

    /// <returns>Quantidade de transações que continuam sem categoria.</returns>
    public int Aplicar(IEnumerable<TransacaoImportada> transacoes)
    {
        var semCategoria = 0;
        foreach (var t in transacoes)
        {
            var norm = TextoNormalizador.Normalizar(t.Descricao);
            t.CategoriaSugerida =
                _regras.FirstOrDefault(r => norm.Contains(r.padrao)).categoria
                ?? (_historico.TryGetValue(norm, out var c) ? c : null);
            if (t.CategoriaSugerida is null) semCategoria++;
        }
        return semCategoria;
    }
}

