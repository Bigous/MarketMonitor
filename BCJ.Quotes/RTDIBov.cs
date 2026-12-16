using BCJ.B3;
using System.Data;

namespace BCJ.Quotes
{
	public delegate void AfterUpdate(RTDIBov rtdIBov);
	public class RTDIBov : IDisposable
	{
		private const string CNTheoreticalPrice = "Preço teórico";
		private const string CNCotation = "Cotação";
		private const string CNClosed = "Fechamento";
		private const string CNTheoreticalVariation = "Variação Teórica";
		private const string CNVariation = "Variação";

		private readonly IBOV ibov;
		private QuoteFeed? feed;
		private readonly Dictionary<int, Topic> topics = new();
		public long Count { get; set; }
		public string QuoteStatus => feed?.Status ?? "";
		public bool QuotesAvailable => feed?.IsAvailable == true;
		public bool HasFullIndex => feed?.HasFullIndex == true;
		public bool UsesProfit => feed?.IsProfit == true;
		public bool HasTheoreticalQuotes => feed?.HasTheoretical == true;
		public bool HasLiveGap => feed?.HasLiveGap == true;
		public string ContractSummary => feed?.ContractSummary ?? "Vencimento indisponível";

		public double TheoreticalQuantity { get => ibov.TheoreticalQuantity; }
		public double Reductor { get => ibov.Reductor; }

		public DateTime FromWhen { get => ibov.FromWhen; }

		/// <summary>
		/// DataTable com os dados do IBOV e dados recuperados do Profit. Nunca interagir com ele diretamente. Sempre criar um DataView intermediário para agir com ele para não ter problema de atualização de dados.
		/// </summary>
		public DataTable Data { get => ibov.Data; }

		public Dictionary<int, Topic> Topics { get => topics; }

		public event AfterUpdate? AfterUpdate;

		public event AfterUpdate? AfterGapUpdate;

		public double AjusteWINFUT;
		public double IBOVFechamento;
		public double IBOVUltimo;
		public double WinFut;
		private string IBOVData;

		private RTDIBov(IBOV ib)
		{
			ibov = ib;
			IBOVData = "";
		}

		private static double CalcVariacao(double cotacao, double precoTeorico, double fechamento)
		{

			if (precoTeorico == 0)
			{
				return fechamento == 0 || cotacao == 0 ? 0 : (cotacao - fechamento) / fechamento;
			}
			else
			{
				return 0.0;
			}
		}

		private static double CalcVariacaoTeorica(double cotacao, double precoTeorico)
		{
			if (precoTeorico == 0)
			{
				return 0.0;
			}
			else
			{
				return cotacao == 0 ? 0 : (precoTeorico - cotacao) / cotacao;
			}
		}

		#region Topic Update Events
		private void OnUpdateCotation(Topic t)
		{
			if (t.Reference is DataRow row && t.LastReceivedValue is double cotacao && t.RtdCode == $"{row["Code"]}_B_0")
			{
				double precoTeorico = row[CNTheoreticalPrice] as double? ?? 0.0;
				double fechamento = row[CNClosed] as double? ?? 0.0;

				row.BeginEdit();
				row[CNCotation] = cotacao;
				row[CNTheoreticalVariation] = CalcVariacaoTeorica(cotacao, precoTeorico);
				row[CNVariation] = CalcVariacao(cotacao, precoTeorico, fechamento);
				row.EndEdit();
			}
		}

		private void OnUpdateTheoreticalPrice(Topic t)
		{
			if (t.Reference is DataRow row && t.LastReceivedValue is double precoTeorico && t.RtdCode == $"{row["Code"]}_B_0")
			{
				double cotacao = row[CNCotation] as double? ?? 0.0;
				double fechamento = row[CNClosed] as double? ?? 0.0;

				row.BeginEdit();
				row[CNTheoreticalPrice] = precoTeorico;
				row[CNTheoreticalVariation] = CalcVariacaoTeorica(cotacao, precoTeorico);
				row[CNVariation] = CalcVariacao(cotacao, precoTeorico, fechamento);
				row.EndEdit();
			}
		}

		private void OnUpdateClose(Topic t)
		{
			if (t.Reference is DataRow row && t.LastReceivedValue is double fechamento && t.RtdCode == $"{row["Code"]}_B_0")
			{
				double precoTeorico = row[CNTheoreticalPrice] as double? ?? 0.0;
				double cotacao = row[CNCotation] as double? ?? 0.0;

				row.BeginEdit();
				row[CNClosed] = fechamento;
				row[CNTheoreticalVariation] = CalcVariacaoTeorica(cotacao, precoTeorico);
				row[CNVariation] = CalcVariacao(cotacao, precoTeorico, fechamento);
				row.EndEdit();
			}
		}

		#endregion

		public async static Task<RTDIBov> LoadRTDIBov(IReadOnlyList<QuoteProviderRegistration> providers, QuoteSource sources, bool allowLaunch = false)
		{
			var rtdibov = new RTDIBov(await IBOV.LoadIBOV());

			rtdibov.ibov.Data.Columns.Add(CNTheoreticalPrice, typeof(double));
			rtdibov.ibov.Data.Columns.Add(CNCotation, typeof(double));
			rtdibov.ibov.Data.Columns.Add(CNClosed, typeof(double));
			rtdibov.ibov.Data.Columns.Add(CNTheoreticalVariation, typeof(double));
			rtdibov.ibov.Data.Columns.Add(CNVariation, typeof(double));

			var rows = rtdibov.ibov.Data.Rows;

			// Criando os tópicos a serem ouvidos...

			// Topicos referente ao IBOV
			for (int i = 0; i < rows.Count; i++)
			{
				var row = rows[i];
				if (row["Code"] is string code)
				{
					string rtdId = code + "_B_0";

					rtdibov.CreateTopic(new Topic(rtdId, "ULT", row, rtdibov.OnUpdateCotation));
					rtdibov.CreateTopic(new Topic(rtdId, "PRT", row, rtdibov.OnUpdateTheoreticalPrice));
					rtdibov.CreateTopic(new Topic(rtdId, "FEC", row, rtdibov.OnUpdateClose));
				}
			}

			// Tópicos referente aos dados adicionais
			// Ajuste do WINFUT
			rtdibov.CreateTopic(new Topic("WINFUT_F_0", "AJA", rtdibov, t =>
			{
				if (t.Reference is RTDIBov r && t.LastReceivedValue is double val)
				{
					r.AjusteWINFUT = val;
				}
			}));

			// WINFUT - ultimo
			rtdibov.CreateTopic(new Topic("WINFUT_F_0", "ULT", rtdibov, t =>
			{
				if (t.Reference is RTDIBov r && t.LastReceivedValue is double val)
				{
					r.WinFut = val;
				}
			}));

			// Fechamento do IBOV
			rtdibov.CreateTopic(new Topic("IBOV_B_0", "FEC", rtdibov, t =>
			{
				if (t.Reference is RTDIBov r && t.LastReceivedValue is double val)
				{
					r.IBOVFechamento = val;
				}
			}));

			// Ultimo IBOV
			rtdibov.CreateTopic(new Topic("IBOV_B_0", "ULT", rtdibov, t =>
			{
				if (t.Reference is RTDIBov r && t.LastReceivedValue is double val)
				{
					r.IBOVUltimo = val;
				}
			}));

			// IBOV - data de referencia
			rtdibov.CreateTopic(new Topic("IBOV_B_0", "DAT", rtdibov, t =>
			{
				if (t.Reference is RTDIBov r && t.LastReceivedValue is string str)
				{
					r.IBOVData = str;
					r.AfterGapUpdate?.Invoke(r);
				}
			}));

			// Inicia a atualização agora que está tudo setado corretamente.
			rtdibov.feed = new QuoteFeed(rtdibov.topics, () =>
			{
				rtdibov.Count++;
				rtdibov.AfterUpdate?.Invoke(rtdibov);
			});
			try
			{
				await rtdibov.feed.StartAsync(providers, sources, allowLaunch);
			}
			catch
			{
				rtdibov.Dispose();
				throw;
			}

			return rtdibov;
		}

		public void AddTopic(Topic topic) => feed!.AddTopic(topic);

		private void CreateTopic(Topic topic) => topics.Add(topic.Id, topic);

		public void Dispose()
		{
			feed?.Dispose();
			ibov.Dispose();
		}

		#region IBovUtils

		// TODO: IBovUtils poderiam ser pré-calculados sempre, sem a necessidade de iterar sobre todo o DataSet toda vez, do mesmo modo que a variação é feita... Só precisa ver o que é menos custoso... Outra ideia é ter uma variável que indica se precisa ser recalculado, se precisar, recalcula, se não usa a última calculada.
		public double IBovReal
		{
			get
			{
				double ret = 0.0;
				foreach (DataRow row in Data.Rows)
				{
					double tq = (double)row["Theoretical Quantity"];
					double cot = 0.0;
					if (row[CNCotation] is double cotacao && cotacao > 0.0)
						cot = cotacao;
					else if (row[CNClosed] is double fechamento && fechamento > 0.0)
						cot = fechamento;
					ret += tq * cot;
				}
				return ret / Reductor;
			}
		}

		public double IBovTeorico
		{
			get
			{
				double ret = 0.0;
				foreach (DataRow row in Data.Rows)
				{
					double tq = (double)row["Theoretical Quantity"];
					double cot = 0.0;
					if (row["Preço Teórico"] is double pt && pt > 0.0)
						cot = pt;
					else if (row[CNCotation] is double cotacao && cotacao > 0.0)
						cot = cotacao;
					else if (row[CNClosed] is double fechamento && fechamento > 0.0)
						cot = fechamento;

					ret += tq * cot;
				}
				return ret / Reductor;
			}
		}

		public double IBovTeoricoPonderado
		{
			get
			{
				double ret = 0.0;
				foreach (DataRow row in Data.Rows)
				{
					double tq = (double)row["Theoretical Quantity"];
					double cot = 0.0;
					if (row["Preço Teórico"] is double pt && pt > 0.0)
					{
						if (row[CNClosed] is double fechamento && fechamento > 0.0)
						{
							double variacao = (fechamento - pt) / fechamento;
							if (Math.Abs(variacao) > 0.05)
							{
								// se a variação for maior que 5%, cosiderar 10% da variação (ou seria melhor desconsiderar a variação?)
								// pt = fechamento + (fechamento * variacao * 0.1);
								// Mudei de ideia e estou desconsiderando a variação...
								pt = fechamento;
							}
						}
						cot = pt;
					}
					else if (row[CNCotation] is double cotacao && cotacao > 0.0)
						cot = cotacao;
					else if (row[CNClosed] is double fechamento && fechamento > 0.0)
						cot = fechamento;

					ret += tq * cot;
				}
				return ret / Reductor;
			}
		}

		public int IBovEmLeilao
		{
			get
			{
				int ret = 0;
				foreach (DataRow row in Data.Rows)
				{
					if (row["Preço Teórico"] is double pt && pt > 0.0)
						ret++;
				}
				return ret;
			}
		}

		public double IBovReprLeilao
		{
			get
			{
				double ret = 0.0;
				foreach (DataRow row in Data.Rows)
				{
					if (row["Preço Teórico"] is double pt && pt > 0.0)
						if (row["Theoretical Quantity"] is double tq)
							ret += tq * pt;
				}
				return (ret / Reductor) / IBovTeorico;
			}
		}

		public double GapWinIBov
		{
			get
			{
				return AjusteWINFUT - IBovFechamentoReal;
			}
		}

		public double IBovFechamentoReal
		{
			get
			{
				if (DateTime.Now.ToString("d/M/yyyy") == IBOVData)
					return IBOVFechamento;
				return IBOVUltimo;
			}
		}
		#endregion
	}
}
