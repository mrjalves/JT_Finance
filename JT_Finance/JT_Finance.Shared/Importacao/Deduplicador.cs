namespace JT_Finance.Shared.Importacao;

/// <summary>
/// Calcula a chave de idempotência e marca duplicatas dentro do lote e contra chaves já existentes.
/// Chave: (conta, IdExterno) quando existir; senão hash de data|valor|descrição normalizada|sequência.
/// A "sequência" distingue duas compras idênticas legítimas no mesmo dia.
/// </summary>
public static class Deduplicador
{
    public static void Aplicar(IEnumerable<TransacaoImportada> transacoes, int contaId, ISet<string> chavesExistentes)
    {
        var contagemBase = new Dictionary<string, int>();
        foreach (var t in transacoes)
        {
            string chave;
            if (!string.IsNullOrWhiteSpace(t.IdExterno))
            {
                chave = TextoNormalizador.Sha256($"{contaId}|ID|{t.IdExterno}");
            }
            else
            {
                var @base = $"{contaId}|{t.Data:yyyyMMdd}|{t.Valor.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{TextoNormalizador.Normalizar(t.Descricao)}";
                contagemBase[@base] = contagemBase.GetValueOrDefault(@base) + 1;
                chave = TextoNormalizador.Sha256($"{@base}|{contagemBase[@base]}");
            }

            t.ChaveDedup = chave;
            // Add retorna false se já existia (no banco ou repetido no próprio lote).
            t.Duplicada = !chavesExistentes.Add(chave);
        }
    }
}

