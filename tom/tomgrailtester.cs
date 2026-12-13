// TOMGrailTester — test harness for the ADITRADYTOMETHOD "Reversal Grail" signal.
// Enters on the indicator's GrailSignal (market order on the next bar), stop = the indicator's own
// stop (signal-bar low/high -/+ StopBuffer*ATR, at least MinRisk*ATR), target = TargetR x the real risk
// measured from the actual fill. One position at a time; no reversals, no time exit unless MaxBarsInTrade > 0.
// Every closed trade is appended to Documents\NinjaTrader 8\TOMJournal\tom-journal.csv, which the
// TOMJournal indicator reads (Nemesis/BookDepthIQ-style journal analytics).
#region Using declarations
using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Text;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.Indicators;
#endregion

namespace NinjaTrader.NinjaScript.Strategies
{
	public class TOMGrailTester : Strategy
	{
		private ADITRADYTOMETHOD tom;
		private double atr = double.NaN;
		private readonly System.Collections.Generic.Queue<double> atrSeed = new System.Collections.Generic.Queue<double>();
		private const int AtrLen = 14;

		// pending signal / open trade context
		private int sigBar = -1, sigScore, sigDir;
		private double sigClose, sigStop, sigAtr;
		private DateTime sigTime;
		private double tradeStop, tradeTarget, tradeEntry;
		private int entryBar = -1;
		private string runId;

		public static readonly object FileLock = new object();

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Name = "TOMGrailTester";
				Description = "Backtest / replay harness for the ADITRADYTOMETHOD Reversal Grail signal with fixed R:R. Writes every trade to the TOM journal.";
				Calculate = Calculate.OnBarClose;
				EntriesPerDirection = 1;
				EntryHandling = EntryHandling.AllEntries;
				IsExitOnSessionCloseStrategy = true;
				ExitOnSessionCloseSeconds = 30;
				IsFillLimitOnTouch = false;
				MaximumBarsLookBack = MaximumBarsLookBack.TwoHundredFiftySix;
				OrderFillResolution = OrderFillResolution.Standard;
				Slippage = 0;
				StartBehavior = StartBehavior.WaitUntilFlat;
				TimeInForce = TimeInForce.Gtc;
				TraceOrders = false;
				RealtimeErrorHandling = RealtimeErrorHandling.StopCancelClose;
				StopTargetHandling = StopTargetHandling.PerEntryExecution;
				BarsRequiredToTrade = 40;
				IsInstantiatedOnEachOptimizationIteration = true;

				TargetR = 1.0;
				MinScore = 3;
				TradeLongs = true;
				TradeShorts = true;
				Contracts = 1;
				StopBuffer = 0.1;
				MinRisk = 0.3;
				MaxBarsInTrade = 0;
				UseTimeFilter = false;
				StartTime = 153000;
				EndTime = 215500;
				WriteJournal = true;
				JournalTag = "";
				Variant = 0;
			}
			else if (State == State.DataLoaded)
			{
				ApplyVariant();
				tom = ADITRADYTOMETHOD();
				tom.GrailMinScore = MinScore;
				tom.GrailStopBuffer = StopBuffer;
				tom.GrailMinRisk = MinRisk;
				tom.EnableAlerts = false;
				tom.ShowCloud = false;
				tom.ShowRizzy = false;
				tom.ShowVolPatterns = false;
				tom.ShowEngulf = false;
				tom.ShowSierraTramp = false;
				tom.ShowSierraSqueeze = false;
				runId = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
				journaled = 0;
			}
			else if (State == State.Realtime)
			{
				FlushJournal();
				Diag("realtime");
			}
			else if (State == State.Terminated)
			{
				try { if (tom != null) { FlushJournal(); Diag("terminated"); } } catch { }
			}
		}

		// Journals every closed trade exactly once. OnPositionUpdate is not reliably raised for strategies hosted
		// in the Control Center, so this is also called at the top of every OnBarUpdate (before any new entry).
		private int journaled;
		private void Diag(string where)
		{
			try
			{
				Log(string.Format(CultureInfo.InvariantCulture, "TOMJournal {0} [{1}] write={2} trades={3} journaled={4} -> {5}",
					where, JournalTag, WriteJournal, SystemPerformance != null ? SystemPerformance.AllTrades.Count : -1, journaled, TomJournalFile.PathCsv),
					NinjaTrader.Cbi.LogLevel.Information);
			}
			catch { }
		}
		private void FlushJournal()
		{
			if (!WriteJournal || SystemPerformance == null) return;
			while (journaled < SystemPerformance.AllTrades.Count)
				AppendJournal(SystemPerformance.AllTrades[journaled++]);
		}

		// Wilder ATR(14) seeded with an SMA — identical to the indicator's internal ATR (PEma wilder=true).
		private void StepAtr()
		{
			double h = High[0], l = Low[0];
			double tr = CurrentBar > 0 ? Math.Max(h - l, Math.Max(Math.Abs(h - Close[1]), Math.Abs(l - Close[1]))) : h - l;
			if (double.IsNaN(atr))
			{
				atrSeed.Enqueue(tr);
				if (atrSeed.Count > AtrLen) atrSeed.Dequeue();
				if (atrSeed.Count == AtrLen) { double s = 0; foreach (double q in atrSeed) s += q; atr = s / AtrLen; atrSeed.Clear(); }
				return;
			}
			atr = atr + (tr - atr) / AtrLen;
		}

		private bool InWindow()
		{
			if (!UseTimeFilter) return true;
			int t = ToTime(Time[0]);
			return StartTime <= EndTime ? (t >= StartTime && t <= EndTime) : (t >= StartTime || t <= EndTime);
		}

		protected override void OnBarUpdate()
		{
			StepAtr();
			if (Position.MarketPosition == MarketPosition.Flat) FlushJournal();
			double sig = tom.GrailSignal[0];
			if (CurrentBar < BarsRequiredToTrade || double.IsNaN(atr)) return;

			if (Position.MarketPosition != MarketPosition.Flat)
			{
				if (MaxBarsInTrade > 0 && entryBar >= 0 && CurrentBar - entryBar >= MaxBarsInTrade)
				{
					if (Position.MarketPosition == MarketPosition.Long) ExitLong("Time exit", "TOM");
					else ExitShort("Time exit", "TOM");
				}
				return;
			}
			if (sig == 0 || !InWindow()) return;

			int dir = sig > 0 ? 1 : -1;
			if (dir > 0 && !TradeLongs) return;
			if (dir < 0 && !TradeShorts) return;

			double c = Close[0];
			double risk = dir > 0 ? Math.Max(c - (Low[0] - StopBuffer * atr), MinRisk * atr)
			                      : Math.Max((High[0] + StopBuffer * atr) - c, MinRisk * atr);
			sigBar = CurrentBar; sigScore = (int)Math.Abs(sig); sigDir = dir; sigClose = c; sigAtr = atr; sigTime = Time[0];
			sigStop = Instrument.MasterInstrument.RoundToTickSize(c - dir * risk);
			double tgt = Instrument.MasterInstrument.RoundToTickSize(c + dir * TargetR * risk);

			SetStopLoss("TOM", CalculationMode.Price, sigStop, false);
			SetProfitTarget("TOM", CalculationMode.Price, tgt);
			tradeStop = sigStop; tradeTarget = tgt; tradeEntry = c;
			if (dir > 0) EnterLong(Contracts, "TOM"); else EnterShort(Contracts, "TOM");
		}

		protected override void OnExecutionUpdate(Execution execution, string executionId, double price, int quantity,
			MarketPosition marketPosition, string orderId, DateTime time)
		{
			if (execution.Order == null || execution.Order.Name != "TOM" || execution.Order.OrderState != OrderState.Filled) return;
			// Re-anchor the target to the real fill so the trade is a true TargetR : 1.
			double fill = execution.Order.AverageFillPrice;
			int dir = execution.Order.IsLong ? 1 : -1;
			double risk = dir * (fill - sigStop);
			tradeEntry = fill; entryBar = CurrentBar;
			if (risk <= 0)
			{
				// gapped through the stop: leave immediately at market
				if (dir > 0) ExitLong("Gap stop", "TOM"); else ExitShort("Gap stop", "TOM");
				return;
			}
			tradeTarget = Instrument.MasterInstrument.RoundToTickSize(fill + dir * TargetR * risk);
			SetProfitTarget("TOM", CalculationMode.Price, tradeTarget);
		}

		protected override void OnPositionUpdate(Position position, double averagePrice, int quantity, MarketPosition marketPosition)
		{
			if (marketPosition != MarketPosition.Flat) return;
			FlushJournal();
			entryBar = -1;
		}


		// Variant grid for multi-instance stress tests: dir (+1 long / -1 short), TargetR, MinScore, StopBuffer, MinRisk.
		private static readonly double[,] VariantGrid = new double[,]
		{
			{ +1, 1,   2, 0.1,  0.3 }, { -1, 1,   2, 0.1,  0.3 }, { +1, 2,   2, 0.1,  0.3 }, { -1, 2,   2, 0.1,  0.3 },   //  1- 4
			{ +1, 1,   3, 0.1,  0.3 }, { -1, 1,   3, 0.1,  0.3 }, { +1, 2,   3, 0.1,  0.3 }, { -1, 2,   3, 0.1,  0.3 },   //  5- 8
			{ +1, 1.5, 3, 0.1,  0.3 }, { -1, 1.5, 3, 0.1,  0.3 },                                                         //  9-10
			{ +1, 1,   3, 0.25, 0.5 }, { -1, 1,   3, 0.25, 0.5 }, { +1, 2,   3, 0.25, 0.5 }, { -1, 2,   3, 0.25, 0.5 },   // 11-14
			{ +1, 1,   4, 0.1,  0.3 }, { -1, 1,   4, 0.1,  0.3 }, { +1, 2,   4, 0.1,  0.3 }, { -1, 2,   4, 0.1,  0.3 },   // 15-18
			{ +1, 3,   3, 0.1,  0.3 }, { -1, 3,   3, 0.1,  0.3 },                                                         // 19-20
			{ +1, 1,   1, 0.1,  0.3 }, { -1, 1,   1, 0.1,  0.3 }, { +1, 2,   1, 0.1,  0.3 }, { -1, 2,   1, 0.1,  0.3 },   // 21-24
			{ +1, 1,   3, 0.1,  0.6 }, { -1, 1,   3, 0.1,  0.6 }, { +1, 1.5, 3, 0.1,  0.6 }, { -1, 1.5, 3, 0.1,  0.6 },   // 25-28
			{ +1, 2,   3, 0.1,  0.6 }, { -1, 2,   3, 0.1,  0.6 },                                                         // 29-30
		};

		private void ApplyVariant()
		{
			if (Variant <= 0) return;
			int i = Math.Min(Variant, VariantGrid.GetLength(0)) - 1;
			int dir = (int)VariantGrid[i, 0];
			TradeLongs = dir > 0; TradeShorts = dir < 0;
			TargetR = VariantGrid[i, 1]; MinScore = (int)VariantGrid[i, 2];
			StopBuffer = VariantGrid[i, 3]; MinRisk = VariantGrid[i, 4];
			if (string.IsNullOrEmpty(JournalTag))
				JournalTag = string.Format(CultureInfo.InvariantCulture, "v{0:00}-{1}-{2:0.#}R-s{3}-b{4:0.##}-m{5:0.##}",
					i + 1, dir > 0 ? "L" : "S", TargetR, MinScore, StopBuffer, MinRisk);
		}

		private static string Q(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
		private static string F(double v, string fmt = "0.########") { return double.IsNaN(v) ? "" : v.ToString(fmt, CultureInfo.InvariantCulture); }

		public static string JournalHeader =
			"run_id,source,mode,account,strategy,instrument,bars,target_r,min_score,tag,side,qty,score,signal_time,entry_time,exit_time,minutes,"
			+ "signal_close,entry,stop,target,exit,exit_reason,risk_ticks,pnl_ticks,pnl_usd,fees_usd,net_usd,r,mae_ticks,mfe_ticks,atr,notes";

		private void AppendJournal(Trade t)
		{
			try
			{
				double tick = Instrument.MasterInstrument.TickSize;
				double riskTicks = Math.Abs(tradeEntry - sigStop) / tick;
				double net = t.ProfitCurrency;            // NT trade P&L in currency (commission is reported separately)
				double fees = t.Commission;
				double netAfterFees = net - fees;
				double riskUsd = riskTicks * tick * Instrument.MasterInstrument.PointValue * t.Quantity;
				double r = riskUsd > 0 ? net / riskUsd : double.NaN;
				string acct = Account != null ? Account.Name : "";
				string mode = State == State.Historical ? "BACKTEST" : acct.StartsWith("Playback", StringComparison.OrdinalIgnoreCase) ? "PLAYBACK"
					: acct.StartsWith("Sim", StringComparison.OrdinalIgnoreCase) ? "SIM" : "LIVE";
				string bars = BarsPeriod.Value + " " + BarsPeriod.BarsPeriodType;
				string line = string.Join(",", new[] {
					runId, "strategy", mode, Q(acct), Q(Name), Q(Instrument.FullName), Q(bars), F(TargetR, "0.##"), MinScore.ToString(CultureInfo.InvariantCulture), Q(JournalTag),
					t.Entry.MarketPosition == MarketPosition.Long ? "long" : "short", t.Quantity.ToString(CultureInfo.InvariantCulture), sigScore.ToString(CultureInfo.InvariantCulture),
					sigTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), t.Entry.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
					t.Exit.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), F((t.Exit.Time - t.Entry.Time).TotalMinutes, "0.0"),
					F(sigClose), F(t.Entry.Price), F(sigStop), F(tradeTarget), F(t.Exit.Price), Q(t.Exit.Name), F(riskTicks, "0.#"),
					F(t.ProfitTicks, "0.#"), F(net, "0.00"), F(fees, "0.00"), F(netAfterFees, "0.00"), F(r, "0.000"),
					F(t.MaeTicks, "0.#"), F(t.MfeTicks, "0.#"), F(sigAtr, "0.####"), Q("") });
				TomJournalFile.Append(line);
			}
			catch (Exception e)
			{
				Print("TOMGrailTester journal write failed: " + e.Message);
				try { Log("TOMJournal write failed [" + JournalTag + "]: " + e.Message, NinjaTrader.Cbi.LogLevel.Warning); } catch { }
			}
		}

		#region Properties
		[NinjaScriptProperty, Range(0, 99)]
		[Display(Name = "Variant (0 = manual, 1-30 = preset grid)", Order = 0, GroupName = "1. Test")]
		public int Variant { get; set; }

		[NinjaScriptProperty, Range(0.25, 10)]
		[Display(Name = "Target (R multiple)", Order = 1, GroupName = "1. Test")]
		public double TargetR { get; set; }

		[NinjaScriptProperty, Range(1, 4)]
		[Display(Name = "Minimum Grail score (1-4)", Order = 2, GroupName = "1. Test")]
		public int MinScore { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "Trade longs", Order = 3, GroupName = "1. Test")]
		public bool TradeLongs { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "Trade shorts", Order = 4, GroupName = "1. Test")]
		public bool TradeShorts { get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		[Display(Name = "Contracts", Order = 5, GroupName = "1. Test")]
		public int Contracts { get; set; }

		[NinjaScriptProperty, Range(0, 5)]
		[Display(Name = "Stop buffer (x ATR)", Order = 6, GroupName = "1. Test")]
		public double StopBuffer { get; set; }

		[NinjaScriptProperty, Range(0, 5)]
		[Display(Name = "Minimum risk (x ATR)", Order = 7, GroupName = "1. Test")]
		public double MinRisk { get; set; }

		[NinjaScriptProperty, Range(0, 10000)]
		[Display(Name = "Max bars in trade (0 = off)", Order = 8, GroupName = "1. Test")]
		public int MaxBarsInTrade { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "Use time filter", Order = 1, GroupName = "2. Session")]
		public bool UseTimeFilter { get; set; }

		[NinjaScriptProperty, Range(0, 235959)]
		[Display(Name = "Start time (HHmmss, chart time)", Order = 2, GroupName = "2. Session")]
		public int StartTime { get; set; }

		[NinjaScriptProperty, Range(0, 235959)]
		[Display(Name = "End time (HHmmss, chart time)", Order = 3, GroupName = "2. Session")]
		public int EndTime { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "Write TOM journal (CSV)", Order = 1, GroupName = "3. Journal")]
		public bool WriteJournal { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "Journal tag", Order = 2, GroupName = "3. Journal")]
		public string JournalTag { get; set; }
		#endregion
	}

	/// <summary>Shared, thread-safe access to the TOM journal file (strategy iterations in the Strategy Analyzer run in parallel).</summary>
	public static class TomJournalFile
	{
		private static readonly object sync = new object();
		public static string Dir { get { return Path.Combine(NinjaTrader.Core.Globals.UserDataDir, "TOMJournal"); } }
		public static string PathCsv { get { return Path.Combine(Dir, "tom-journal.csv"); } }

		public static void Append(string line)
		{
			lock (sync)
			{
				Directory.CreateDirectory(Dir);
				bool fresh = !File.Exists(PathCsv);
				using (var w = new StreamWriter(PathCsv, true, new UTF8Encoding(false)))
				{
					if (fresh) w.WriteLine(TOMGrailTester.JournalHeader);
					w.WriteLine(line);
				}
			}
		}
	}
}
