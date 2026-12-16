using BCJ.Profit;
using BCJ.MetaTrader5;
using BCJ.Quotes;
using MaterialSkin;
using MaterialSkin.Controls;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Text;

namespace IBOVTracker
{
	public partial class FormIBOVTracker : MaterialForm, IDisposable
	{
		private RTDIBov? ibov;
		private readonly Label contractDetails = new() { Dock = DockStyle.Fill };
		public FormIBOVTracker()
		{
			InitializeComponent();
			tableLayoutPanel2.RowCount = 10;
			tableLayoutPanel2.RowStyles[8] = new RowStyle(SizeType.Absolute, 55);
			tableLayoutPanel2.RowStyles[9] = new RowStyle(SizeType.Percent, 100);
			tableLayoutPanel2.SetRow(CopyIBOVButton, 9);
			tableLayoutPanel2.SetRow(TopSwitch, 9);
			tableLayoutPanel2.Controls.Add(contractDetails, 0, 8);
			tableLayoutPanel2.SetColumnSpan(contractDetails, 2);
			Height += 55;
			FormClosed += (_, _) => ibov?.Dispose();
			GAPTB.TextChanged += (_, _) => OnAfterIBOVUpdate();
			var materialSkinManager = MaterialSkinManager.Instance;
			materialSkinManager.AddFormToManage(this);
			materialSkinManager.Theme = MaterialSkinManager.Themes.DARK;
		}

		private void CopyIBOVButton_Click(object sender, EventArgs e)
		{
			if (ibov is not null)
			{
				StringBuilder sb = new(ibov.Data.Rows.Count * 6);
				foreach (DataRow row in ibov.Data.Rows)
				{
					sb.Append($"{row["Code"]}, ");
				}
				sb.Length -= 2;
				Clipboard.SetText(sb.ToString());
				StatusLabel.Text = "IBOV copiado para o clipboard";
			}
		}

		#region Data Loader

		private void ConfigureIbovDGV(DataGridView dgv, Dictionary<string, string> columnFormats, List<string>? visibleColumns = null)
		{
			if (ibov == null) return;

			dgv.DataSource = new DataView(ibov.Data);
			foreach (DataGridViewColumn col in dgv.Columns)
			{
				col.Visible = visibleColumns == null || visibleColumns.Contains(col.Name);
				if (col.Visible)
				{
					col.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCellsExceptHeader;
					if (columnFormats.TryGetValue(col.Name, out string? format))
					{
						col.DefaultCellStyle.Format = format;
					}
				}
			}

			dgv.CellFormatting += (object? sender, DataGridViewCellFormattingEventArgs e) =>
			{
				if (e.Value is double price && e.CellStyle.Format == "C" && price == 0)
				{
					e.Value = "—";
					e.FormattingApplied = true;
					return;
				}
				if (e.Value is double val && e.CellStyle.Format == "P")
				{
					if (val > 0.0)
						e.CellStyle.ForeColor = Color.DarkGreen;
					else
						e.CellStyle.ForeColor = Color.Red;
				}
				else
				{
					e.CellStyle.ForeColor = Color.FromArgb(20, 20, 20);
				}
			};

			dgv.CellFormatting += (object? sender, DataGridViewCellFormattingEventArgs e) =>
			{
				if (e.Value is double val && e.CellStyle.Format == "P")
				{
					if (val >= -0.05 && val <= 0.05)
						e.CellStyle.BackColor = Color.White;
					else
						e.CellStyle.BackColor = Color.Yellow;
				}
			};
		}

		private void MaintainDGVOk()
		{
			LeilaoValDGV.ClearSelection();
			LeilaoDesDGV.ClearSelection();
			MercadoValDGV.ClearSelection();
			MercadoDesDGV.ClearSelection();

			LeilaoValDGV.FirstDisplayedScrollingRowIndex = 0;
			LeilaoDesDGV.FirstDisplayedScrollingRowIndex = 0;
			MercadoValDGV.FirstDisplayedScrollingRowIndex = 0;
			MercadoDesDGV.FirstDisplayedScrollingRowIndex = 0;
		}


		private async void LoadData()
		{
			StatusLabel.Text = "Carregando a carteira da B3 e as cotações...";
			try
			{
				QuoteProviderRegistration[] providers = [ProfitQuotes.Registration, MetaTraderQuoteProvider.Registration];
				var sources = QuoteSources.OpenTerminals(providers);
				bool allowLaunch = sources == QuoteSource.None;
				if (allowLaunch)
				{
					var profit = new TaskDialogButton("Profit");
					var metaTrader = new TaskDialogButton("MetaTrader 5");
					var choice = TaskDialog.ShowDialog(this, new TaskDialogPage
					{
						Heading = "Qual terminal você quer abrir?",
						Buttons = { profit, metaTrader, TaskDialogButton.Cancel },
						AllowCancel = true,
					});
					if (choice != profit && choice != metaTrader)
					{
						StatusLabel.Text = "Nenhuma fonte de cotações selecionada.";
						return;
					}
					sources = choice == profit ? QuoteSource.Profit : QuoteSource.MetaTrader;
				}
				ibov = await RTDIBov.LoadRTDIBov(providers, sources, allowLaunch);
				if (IsDisposed)
				{
					ibov.Dispose();
					return;
				}

				// DataGrids
				var columnFormats = new Dictionary<string, string>()
				{
					{"Theoretical Quantity", "N"},
					{"Part. (%)", "N"},
					{"Preço teórico", "C"},
					{"Cotação", "C"},
					{"Fechamento", "C"},
					{"Variação", "P"},
					{"Variação Teórica", "P"}
				};

				// IBOV
				ConfigureIbovDGV(IBOVDGV, columnFormats);

				// Leilões
				var leilaoCols = new List<string>() { "Code", "Variação Teórica" };

				// Leilao Valorização
				ConfigureIbovDGV(LeilaoValDGV, columnFormats, leilaoCols);
				LeilaoValDGV.Sort(LeilaoValDGV.Columns["Variação Teórica"]!, ListSortDirection.Descending);

				// Leilao Desvalorização
				ConfigureIbovDGV(LeilaoDesDGV, columnFormats, leilaoCols);
				LeilaoDesDGV.Sort(LeilaoDesDGV.Columns["Variação Teórica"]!, ListSortDirection.Ascending);

				// Mercados
				var mercadoCols = new List<string>() { "Code", "Variação" };

				// Mercados Valorização
				ConfigureIbovDGV(MercadoValDGV, columnFormats, mercadoCols);
				MercadoValDGV.Sort(MercadoValDGV.Columns["Variação"]!, ListSortDirection.Descending);

				// Mercados Desvalorização
				ConfigureIbovDGV(MercadoDesDGV, columnFormats, mercadoCols);
				MercadoDesDGV.Sort(MercadoDesDGV.Columns["Variação"]!, ListSortDirection.Ascending);

				MaintainDGVOk();

				ReductorLabel.Text = $"Redutor: {ibov.Reductor.ToString(CultureInfo.CurrentCulture)}";
				DateLabel.Text = ibov.FromWhen.Date.ToString("d");
				GAPTB.Text = ibov.UsesProfit ? ibov.GapWinIBov.ToString("#") : "";

				void lamb(RTDIBov r)
				{
					if (!this.IsDisposed)
						this.Invoke((MethodInvoker)delegate { OnAfterIBOVUpdate(); });
				}

				ibov.AfterUpdate += lamb;
				lamb(ibov);
			}
			catch (Exception e)
			{
				StatusLabel.Text = $"{e.Message} - tente mais tarde.";
			}
		}

		private void OnAfterIBOVUpdate()
		{
			if (ibov == null)
				return;
			try
			{
				StatusLabel.Text = ibov.QuoteStatus;
				contractDetails.Text = $"────────────────────\n{ibov.ContractSummary}";
				IBOVLabel.Text = ibov.QuotesAvailable && ibov.HasFullIndex ? ibov.IBovReal.ToString("#") : "—";
				WINFUTLabel.Text = ibov.QuotesAvailable && ibov.WinFut > 0 ? ibov.WinFut.ToString("#") : "—";
				bool theoretical = ibov.QuotesAvailable && ibov.HasTheoreticalQuotes;
				IBOVTeoricoLabel.Text = theoretical ? ibov.IBovTeorico.ToString("#") : "—";
				bool hasGap = double.TryParse(GAPTB.Text, out double gap) && double.IsFinite(gap);
				bool showGap = hasGap && theoretical && ibov.WinFut > 0;
				bool showLiveGap = hasGap && ibov.HasLiveGap;
				materialLabel5.Text = ibov.HasLiveGap ? "Gap atual" : "GAP Teórico";
				double gapTeorico = (showLiveGap ? ibov.IBOVUltimo : ibov.IBovTeorico) + gap - ibov.WinFut;
				double gapPonderado = ibov.IBovTeoricoPonderado + gap - ibov.WinFut;
				GapTeoricoLabel.Text = showGap || showLiveGap ? gapTeorico.ToString("#") : "—";
				GapTeoricoLabel.UseAccent = (showGap || showLiveGap) && gapTeorico < 0.0;
				GapPonderadoLabel.Text = showGap ? gapPonderado.ToString("#") : "—";
				GapPonderadoLabel.UseAccent = showGap && gapPonderado < 0.0;

				EmLeilaoLabel.Text = theoretical ? ibov.IBovEmLeilao.ToString() : "—";
				ReprLeilaoLabel.Text = theoretical ? ibov.IBovReprLeilao.ToString("0.00%") : "—";

				CalcLabel.Text = $"IBOV: {IBOVLabel.Text} | Teórico: {IBOVTeoricoLabel.Text}";

				MaintainDGVOk();
			}
			catch
			{
				// FIXME: Alguns race condition podem gerar problemas... especialmente se o excel estiver executando o RTD ao mesmo tempo que esta aplicação... o Profit não envia corretamente os valores pra quem pediu. Envia todos para todo mundo que conectou.
			}
		}
		#endregion

		private void FormIBOVTracker_Load(object sender, EventArgs e) => LoadData();

		private void TopSwitch_CheckedChanged(object sender, EventArgs e)
		{
			this.TopMost = TopSwitch.Checked;
			if (TopSwitch.Checked)
			{
				StatusLabel.Text = "Janela com TopMost";
			}
			else
			{
				StatusLabel.Text = "Janela sem TopMost";
			}
		}

		#region IDisposable
		private bool isDisposing = false;
		public new void Dispose()
		{
			lock (this)
			{
				if (isDisposing) return;
				isDisposing = true;
			}
			if (ibov != null) ibov.Dispose();
			base.Dispose();
			GC.SuppressFinalize(this);
		}
		#endregion
	}
}
