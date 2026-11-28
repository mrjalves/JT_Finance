using JT_Aplicacao.Classes;
using JT_UserInterface.Shared.Services.Comum;
using JT_Aplicacao;

using JT_Classes;
using JT_Classes.Financeiro;
using JT_Classes.structs;

using JT_Servicos;
using JT_Servicos.Financeiro;

using Microsoft.AspNetCore.Components;

using System;
using System.Collections.Generic;
using System.Text;

namespace JT_Finance.Shared.Components.Grids
{
    public partial class GridDespesas : ComponentBase
    {
        [Parameter] public bool IsLoading { get; set; }
        [Parameter] public EventCallback<sDespesa> OnDuplicar { get; set; }
        [Parameter] public EventCallback<int> OnEditar { get; set; }
        [Parameter] public EventCallback<int> OnRemover { get; set; }
        [Parameter] public bool HideActions { get; set; } = false;
        [Parameter] public List<sDespesa>? Despesas { get; set; }
        [Parameter] public int PageSize { get; set; } = 100;

        [Inject] public JT_UserInterface.Shared.Services.Comum.HotkeysDisplayService HotkeysDisplay { get; set; } = default!;

        private List<sDespesa> listaTodasDespesas = new();
        

        private const string KeyDescricao = nameof(sDespesa.Descricao);
        private const string KeyValor = nameof(sDespesa.Valor);
        private const string KeyData = nameof(sDespesa.DataDespesa);
        private const string KeyVencimento = "Vencimento";
        private const string KeyCategoria = "Categoria";
        private const string KeyTipo = "Tipo";
        private const string KeyCartaoParcela = "CartaoParcela";
        private const string KeyPaga = "Paga";

        private IEnumerable<sDespesa> ItensBase =>
            (Despesas ?? listaTodasDespesas) ?? Enumerable.Empty<sDespesa>();

        public int CurrentPage { get; set; } = 1;
        private IEnumerable<sDespesa> ItensPaginados =>
            ItensBase.Skip((CurrentPage - 1) * PageSize).Take(PageSize);

        private void MudarPagina(int novaPagina)
        {
            CurrentPage = novaPagina;
            StateHasChanged();
        }

        // Totais
        private int QtdDespesas => ItensBase.Count();
        private decimal TotalDespesas => ItensBase.Sum(d => d.Valor);
        private decimal TotalPagas => ItensBase.Where(d => d.DespesaPaga).Sum(d => d.Valor);
        private decimal TotalPendentes => TotalDespesas - TotalPagas;

        private static readonly IReadOnlyDictionary<string, Func<sDespesa, IComparable?>> SortSelectors
            = new Dictionary<string, Func<sDespesa, IComparable?>>
            {
                [KeyDescricao] = d => d.Descricao,
                [KeyValor] = d => d.Valor,
                [KeyData] = d => d.DataDespesa,
                [KeyCategoria] = d => d.CategoriaStruct.Nome,
                [KeyTipo] = d => d.TipoStruct.Nome,
                [KeyPaga] = d => d.DespesaPaga,
                [KeyVencimento] = d => (d.EhDespesaCartaoCredito && d.DespCartaoCredito.DataVencimento != default)
                ? d.DespCartaoCredito.DataVencimento
                : DateTime.MaxValue,
                [KeyCartaoParcela] = d => d.EhDespesaCartaoCredito && !string.IsNullOrEmpty(d.Cartao.Nome)
                ? $"{d.Cartao.Nome}|{d.DespCartaoCredito.NumeroParcela:000000}"
                : "~"
            };

        protected override async Task OnInitializedAsync()
        {
            await HotkeysDisplay.InicializarAsync();
            DespesaService.OnDataChanged += AtualizarDadosDaPagina;
            await CarregarDependencias();
            ConfigurarFiltros();
        }

        private async void AtualizarDadosDaPagina()
        {
            await InvokeAsync(async () =>
            {
                await CarregarDependencias();
                StateHasChanged();
            });
        }

        private async Task CarregarDependencias()
        {
            IsLoading = true;
            await Task.WhenAll(
                CarregarDespesas()
            );
            IsLoading = false;
        }

        private async Task CarregarDespesas(string whereClause = "")
        {
            if (whereClause != "")
                Despesas = await DespesaService.ObterDespesasAsync(whereClause);
            else
                listaTodasDespesas = await DespesaService.ObterTodasDespesasAsync();
        }

        

        private void ConfigurarFiltros()
        {
            var filtros = Despesa.GetFiltros();
            FiltroService.RegistrarFiltros(filtros, AplicarFiltros, AplicarPesquisa);
        }

        private Task AplicarPesquisa(string searchTerm)
        {
            if (string.IsNullOrWhiteSpace(searchTerm))
            {
                Despesas = new List<sDespesa>(listaTodasDespesas);
            }
            else
            {
                // Otimiza��o: Evitar chamadas desnecess�rias ao LevenshteinDistance
                var lowerSearchTerm = searchTerm.ToLower();
                Despesas = listaTodasDespesas
                   .Where(d => d.Descricao.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)
                        || (Math.Abs(d.Descricao.Length - searchTerm.Length) <= 2
                            && Filtro.LevenshteinDistance(d.Descricao.ToLower(), lowerSearchTerm) <= 2))
                   .ToList();
            }
            StateHasChanged();
            return Task.CompletedTask;
        }

        private async Task AplicarFiltros(List<Filtro> filtros)
        {
            try
            {
                CurrentPage = 1;
                Despesas = await DespesaService.FiltrarDespesasAsync(filtros);
            }
            catch (Exception ex)
            {
                DespesaService.NotificarErro("Erro ao filtrar", ex.Message);
            }
            StateHasChanged();
        }

        // --- A��es adicionadas ---
        private async Task PagarDespesaAsync(sDespesa despesa)
        {
            var entidade = await DespesaService.ObterDespesaPorIdAsync(despesa.Id) ?? despesa.ToEntity();
            entidade.DespesaPaga = true;
            entidade.DataPagamento = DateTime.Today;

            await DespesaService.SalvarDespesaAsync(entidade);
        }

        private void AbrirFaturaDoCartao(sDespesa despesa)
        {
            if (despesa.EhDespesaCartaoCredito && despesa.DespCartaoCredito.IdCartao > 0)
            {
                var dv = despesa.DespCartaoCredito.DataVencimento;
                NavigationManager.NavigateTo($"/fatura/{despesa.DespCartaoCredito.IdCartao}/{dv.Year}-{dv.Month}");
            }
        }

        private async Task ImportarDespesasAsync(List<Dictionary<string, string>> linhas)
        {
            if (linhas == null || !linhas.Any()) return;

            var tipos = await CategoriaService.ListarPorPapelAsync("Despesa", "TipoDespesa");
            var categorias = await CategoriaService.ListarPorPapelAsync("Despesa", "Categoria");
            int tipoPadrao = tipos.FirstOrDefault().Id;
            int categoriaPadrao = categorias.FirstOrDefault().Id;

            var valoresExtraidos = new List<(Dictionary<string, string> Linha, decimal Valor)>();
            bool temNegativo = false;
            bool temPositivo = false;

            foreach (var linha in linhas)
            {
                var valorBruto = ObterCampo(linha, "Valor", "Amount", "Quantia", "Total", "Preco", "Preço", "Valor (R$)");
                if (!TentarConverterValor(valorBruto, out var valor) || valor == 0m) continue;
                if (valor < 0) temNegativo = true;
                else temPositivo = true;
                valoresExtraidos.Add((linha, valor));
            }

            // Se o extrato mistura créditos (+) e débitos (-), importa apenas os débitos como despesas.
            bool filtrarApenasNegativos = temNegativo && temPositivo;
            var despesasParaSalvar = new List<Despesa>();

            foreach (var (linha, valor) in valoresExtraidos)
            {
                if (filtrarApenasNegativos && valor > 0) continue;

                var descricao = ObterCampo(linha, "Descricao", "Descrição", "Historico", "Histórico", "Memo", "Estabelecimento", "Lancamento", "Lançamento", "Nome", "Title");
                if (string.IsNullOrWhiteSpace(descricao)) descricao = "Despesa importada";

                var dataBruta = ObterCampo(linha, "Data", "DataDespesa", "Data da Compra", "Data_Despesa", "Vencimento", "Date", "DTPOSTED");
                var data = TentarConverterData(dataBruta, out var d) ? d : DateTime.Today;

                var tipoNome = ObterCampo(linha, "Tipo", "TipoDespesa", "Tipo de Despesa");
                var catNome = ObterCampo(linha, "Categoria", "Subcategoria");
                var pagaBruto = ObterCampo(linha, "Paga", "DespesaPaga", "Pago", "Status", "Situacao", "Situação");
                var obs = ObterCampo(linha, "Observacao", "Observação", "Obs", "Nota");

                int tipoId = !string.IsNullOrWhiteSpace(tipoNome)
                    ? (tipos.FirstOrDefault(t => string.Equals(t.Descricao, tipoNome.Trim(), StringComparison.OrdinalIgnoreCase)).Id is int tid && tid > 0 ? tid : tipoPadrao)
                    : tipoPadrao;
                int catId = !string.IsNullOrWhiteSpace(catNome)
                    ? (categorias.FirstOrDefault(c => string.Equals(c.Descricao, catNome.Trim(), StringComparison.OrdinalIgnoreCase)).Id is int cid && cid > 0 ? cid : categoriaPadrao)
                    : categoriaPadrao;

                bool paga = pagaBruto != null && (
                    pagaBruto.Equals("sim", StringComparison.OrdinalIgnoreCase) ||
                    pagaBruto.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                    pagaBruto.Equals("1", StringComparison.OrdinalIgnoreCase) ||
                    pagaBruto.Equals("paga", StringComparison.OrdinalIgnoreCase) ||
                    pagaBruto.Equals("pago", StringComparison.OrdinalIgnoreCase));

                despesasParaSalvar.Add(new Despesa
                {
                    Descricao = descricao.Trim(),
                    Valor = Math.Abs(valor),
                    DataDespesa = data,
                    TipoDespesa = tipoId,
                    Categoria = catId,
                    DespesaPaga = paga,
                    DataPagamento = paga ? data : null,
                    Observacao = obs,
                    EhDespesaCartaoCredito = false,
                    Status = JT_Aplicacao.Classes.StatusObjeto.Novo
                });
            }

            if (!despesasParaSalvar.Any())
            {
                DespesaService.NotificarErro("Importação", "Nenhuma despesa válida foi identificada no arquivo.");
                return;
            }

            await DespesaService.ImportarDespesasAsync(despesasParaSalvar);
        }

        private static string? ObterCampo(Dictionary<string, string> linha, params string[] chaves)
        {
            foreach (var chave in chaves)
            {
                if (linha.TryGetValue(chave, out var valor) && !string.IsNullOrWhiteSpace(valor))
                    return valor;
            }
            foreach (var kv in linha)
            {
                foreach (var chave in chaves)
                {
                    if (kv.Key.Contains(chave, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(kv.Value))
                        return kv.Value;
                }
            }
            return null;
        }

        private static bool TentarConverterValor(string? bruto, out decimal valor)
        {
            valor = 0m;
            if (string.IsNullOrWhiteSpace(bruto)) return false;

            var s = bruto.Trim().Replace("R$", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "");
            if (s.StartsWith('(') && s.EndsWith(')')) s = "-" + s[1..^1];

            if (s.Contains(',') && s.Contains('.'))
            {
                bool ptBr = s.LastIndexOf(',') > s.LastIndexOf('.');
                var cultura = ptBr ? new System.Globalization.CultureInfo("pt-BR") : System.Globalization.CultureInfo.InvariantCulture;
                return decimal.TryParse(s, System.Globalization.NumberStyles.Number | System.Globalization.NumberStyles.AllowLeadingSign, cultura, out valor);
            }

            if (s.Contains(','))
            {
                return decimal.TryParse(s, System.Globalization.NumberStyles.Number | System.Globalization.NumberStyles.AllowLeadingSign, new System.Globalization.CultureInfo("pt-BR"), out valor);
            }

            return decimal.TryParse(s, System.Globalization.NumberStyles.Number | System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out valor);
        }

        private static bool TentarConverterData(string? bruto, out DateTime data)
        {
            data = default;
            if (string.IsNullOrWhiteSpace(bruto)) return false;

            var s = bruto.Trim();
            string[] formatos = { "dd/MM/yyyy", "dd/MM/yy", "yyyy-MM-dd", "yyyy/MM/dd", "yyyyMMdd", "dd-MM-yyyy" };
            if (DateTime.TryParseExact(s, formatos, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out data))
                return true;

            return DateTime.TryParse(s, new System.Globalization.CultureInfo("pt-BR"), System.Globalization.DateTimeStyles.None, out data)
                || DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out data);
        }
    }
}



