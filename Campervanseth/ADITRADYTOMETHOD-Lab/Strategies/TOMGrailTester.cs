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
		private int sigRiskTicks, sigTgtTicks;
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
				RealtimeErrorHandling = RealtimeErrorHandling.IgnoreAllErrors;   // rejects handled in OnOrderUpdate (flatten, keep running)
				StopTargetHandling = StopTargetHandling.PerEntryExecution;
				BarsRequiredToTrade = 40;
				IsInstantiatedOnEachOptimizationIteration = true;

				TargetR = 1.0;
				MinScore = 3;
				TradeLongs = true;
				TradeShorts = true;
				Invert = false;
				SignalSource = 0;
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
				tom.ShowRizzy = SignalSource == 5 || SignalSource == 6;
				tom.ShowVolPatterns = SignalSource == 4;
				tom.ShowGrail = SignalSource == 0;
				tom.ShowEngulf = false;
				tom.ShowSierraTramp = false;
				tom.ShowSierraSqueeze = false;
				tom.ShowZScore = SignalSource == 7;
				runId = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
				jRows = 0; jOpenQty = 0;
			}
			else if (State == State.Realtime)
			{
				// Anything still open from the historical pass is not a real-time trade: start clean.
				jOpenQty = 0; jExitQty = 0; jEntryOrderId = ""; lastFlatBar = -1;
				Diag("realtime");
			}
			else if (State == State.Terminated)
			{
				try { if (tom != null) Diag("terminated"); } catch { }
			}
		}

		// Trade recorder built from the strategy's own executions. SystemPerformance.AllTrades stays empty for
		// Control Center-hosted strategies on the Playback connection, so the journal cannot rely on it.
		private int jDir, jOpenQty, jExitQty, jRows;
		private double jEntryValue, jExitValue, jComm, jHi, jLo;
		private DateTime jEntryTime, jExitTime;
		private string jExitName = "", jEntryOrderId = "";

		private void RecordExecution(Execution e, double price, int qty, DateTime time)
		{
			if (e == null || e.Order == null || qty <= 0) return;
			int eDir = e.MarketPosition == MarketPosition.Long ? 1 : -1;
			if (e.Order.Name == "TOM")
			{
				if (e.Order.OrderId != jEntryOrderId)
				{
					// A new entry order: close out (or drop) whatever the previous record still holds.
					if (jOpenQty > 0 && jExitQty > 0) FinishTrade();
					jOpenQty = 0; jExitQty = 0; jEntryOrderId = e.Order.OrderId;
					jDir = eDir; jEntryTime = time; jHi = price; jLo = price;
					jEntryValue = 0; jExitValue = 0; jComm = 0; jExitName = "";
				}
				jEntryValue += price * qty; jOpenQty += qty; jComm += e.Commission;
				return;
			}
			if (jOpenQty == 0) return;   // exit of a position whose entry we never saw (e.g. carried over from history)
			jExitValue += price * qty; jExitQty += qty; jComm += e.Commission;
			jExitName = e.Order.Name; jExitTime = time;
			jHi = Math.Max(jHi, price); jLo = Math.Min(jLo, price);
			if (jExitQty >= jOpenQty) FinishTrade();
		}

		private void FinishTrade()
		{
			if (jOpenQty <= 0 || jExitQty <= 0) return;
			if (WriteJournal) AppendJournal();
			jRows++;
			jOpenQty = 0; jExitQty = 0;
		}

		private void Diag(string where)
		{
			try
			{
				Log(string.Format(CultureInfo.InvariantCulture, "TOMJournal {0} [{1}] write={2} rows={3} open={4} -> {5}",
					where, JournalTag, WriteJournal, jRows, jOpenQty, TomJournalFile.PathCsv), NinjaTrader.Cbi.LogLevel.Information);
			}
			catch { }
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
			if (jOpenQty > 0) { jHi = Math.Max(jHi, High[0]); jLo = Math.Min(jLo, Low[0]); }
			double sig = CurrentSignal();   // also keeps the indicator warm on historical bars
			// Outside the Strategy Analyzer (account "Backtest") do not trade the historical load: positions opened there
			// get re-submitted at the real-time transition on Playback (OCO reuse rejections, phantom trades).
			if (State == State.Historical && (Account == null || Account.Name != "Backtest")) return;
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
			// No re-entry on the bar we went flat, nor while old stop/target orders are still being cancelled:
			// at high playback speed this collided with the previous OCO group ("OCO ID cannot be reused").
			if (CurrentBar <= lastFlatBar || HasLiveOrders()) return;

			int dir = sig > 0 ? 1 : -1;
			if (dir > 0 && !TradeLongs) return;
			if (dir < 0 && !TradeShorts) return;

			double c = Close[0];
			double risk = dir > 0 ? Math.Max(c - (Low[0] - StopBuffer * atr), MinRisk * atr)
			                      : Math.Max((High[0] + StopBuffer * atr) - c, MinRisk * atr);
			sigBar = CurrentBar; sigScore = (int)Math.Abs(sig); sigDir = dir; sigClose = c; sigAtr = atr; sigTime = Time[0];
			sigStop = Instrument.MasterInstrument.RoundToTickSize(c - dir * risk);
			double tgt = Instrument.MasterInstrument.RoundToTickSize(c + dir * TargetR * risk);

			// Stop and target in ticks from the actual fill: exact 1:TargetR from the fill, never on the wrong side of
			// the market, and no order modification after the fill (that caused OCO-reuse / stop-above-market rejects).
			int riskTicks = Math.Max(1, (int)Math.Round(risk / TickSize));
			int tgtTicks = Math.Max(1, (int)Math.Round(TargetR * riskTicks));
			int tradeDir = dir;
			if (Invert)
			{
				// Inverted test: opposite side, the signal's target distance becomes the stop and its stop distance the target.
				tradeDir = -dir; int t = riskTicks; riskTicks = tgtTicks; tgtTicks = t;
				sigStop = Instrument.MasterInstrument.RoundToTickSize(c - tradeDir * riskTicks * TickSize);
				tgt = Instrument.MasterInstrument.RoundToTickSize(c + tradeDir * tgtTicks * TickSize);
			}
			sigRiskTicks = riskTicks; sigTgtTicks = tgtTicks; sigDir = tradeDir;
			SetStopLoss("TOM", CalculationMode.Ticks, riskTicks, false);
			SetProfitTarget("TOM", CalculationMode.Ticks, tgtTicks);
			tradeStop = sigStop; tradeTarget = tgt; tradeEntry = c;
			if (tradeDir > 0) EnterLong(Contracts, "TOM"); else EnterShort(Contracts, "TOM");
		}

		protected override void OnExecutionUpdate(Execution execution, string executionId, double price, int quantity,
			MarketPosition marketPosition, string orderId, DateTime time)
		{
			RecordExecution(execution, price, quantity, time);
			if (execution.Order == null || execution.Order.Name != "TOM" || execution.Order.OrderState != OrderState.Filled) return;
			// Stop/target are tick offsets from the fill (set before entry); only record the real levels here.
			double fill = execution.Order.AverageFillPrice;
			int dir = execution.Order.IsLong ? 1 : -1;
			double risk = sigRiskTicks * TickSize;
			tradeEntry = fill; entryBar = CurrentBar;
			sigStop = fill - dir * risk;
			tradeStop = sigStop;
			tradeTarget = fill + dir * sigTgtTicks * TickSize;
		}

		protected override void OnPositionUpdate(Position position, double averagePrice, int quantity, MarketPosition marketPosition)
		{
			if (marketPosition != MarketPosition.Flat) return;
			FinishTrade();   // position is flat: the trade is over even if fill quantities did not line up
			entryBar = -1;
			lastFlatBar = CurrentBar;
		}

		private int lastFlatBar = -1;

		private bool HasLiveOrders()
		{
			foreach (Order o in Orders)
			{
				if (o == null) continue;
				switch (o.OrderState)
				{
					case OrderState.Initialized: case OrderState.Submitted: case OrderState.Accepted: case OrderState.Working:
					case OrderState.TriggerPending: case OrderState.ChangePending: case OrderState.ChangeSubmitted:
					case OrderState.CancelPending: case OrderState.CancelSubmitted:
						return true;
				}
			}
			return false;
		}

		protected override void OnOrderUpdate(Order order, double limitPrice, double stopPrice, int quantity, int filled,
			double averageFillPrice, OrderState orderState, DateTime time, ErrorCode error, string comment)
		{
			if (orderState != OrderState.Rejected) return;
			Log(string.Format("TOMGrailTester [{0}] order '{1}' rejected ({2}) {3}", JournalTag, order.Name, error, comment), NinjaTrader.Cbi.LogLevel.Warning);
			// A rejected stop/target would leave the position naked: flatten instead of terminating the strategy.
			if (Position.MarketPosition == MarketPosition.Long) ExitLong("Reject flat", "TOM");
			else if (Position.MarketPosition == MarketPosition.Short) ExitShort("Reject flat", "TOM");
		}


		// Variant grid for multi-instance stress tests: dir (+1 long / -1 short), TargetR, MinScore, StopBuffer, MinRisk.
		private static readonly double[,] VariantGrid = new double[,]
		{
			{ +1, 1, 2, 0.1, 0.3, 0, 0 }, { -1, 1, 2, 0.1, 0.3, 0, 0 }, { +1, 2, 2, 0.1, 0.3, 0, 0 }, { -1, 2, 2, 0.1, 0.3, 0, 0 },   //  1- 4
			{ +1, 1, 3, 0.1, 0.3, 0, 0 }, { -1, 1, 3, 0.1, 0.3, 0, 0 }, { +1, 2, 3, 0.1, 0.3, 0, 0 }, { -1, 2, 3, 0.1, 0.3, 0, 0 },   //  5- 8
			{ +1, 1.5, 3, 0.1, 0.3, 0, 0 }, { -1, 1.5, 3, 0.1, 0.3, 0, 0 },                                                         //  9-10
			{ +1, 1, 3, 0.25, 0.5, 0, 0 }, { -1, 1, 3, 0.25, 0.5, 0, 0 }, { +1, 2, 3, 0.25, 0.5, 0, 0 }, { -1, 2, 3, 0.25, 0.5, 0, 0 },   // 11-14
			{ +1, 1, 4, 0.1, 0.3, 0, 0 }, { -1, 1, 4, 0.1, 0.3, 0, 0 }, { +1, 2, 4, 0.1, 0.3, 0, 0 }, { -1, 2, 4, 0.1, 0.3, 0, 0 },   // 15-18
			{ +1, 3, 3, 0.1, 0.3, 0, 0 }, { -1, 3, 3, 0.1, 0.3, 0, 0 },                                                         // 19-20
			{ +1, 1, 1, 0.1, 0.3, 0, 0 }, { -1, 1, 1, 0.1, 0.3, 0, 0 }, { +1, 2, 1, 0.1, 0.3, 0, 0 }, { -1, 2, 1, 0.1, 0.3, 0, 0 },   // 21-24
			{ +1, 1, 3, 0.1, 0.6, 0, 0 }, { -1, 1, 3, 0.1, 0.6, 0, 0 }, { +1, 1.5, 3, 0.1, 0.6, 0, 0 }, { -1, 1.5, 3, 0.1, 0.6, 0, 0 },   // 25-28
			{ +1, 2, 3, 0.1, 0.6, 0, 0 }, { -1, 2, 3, 0.1, 0.6, 0, 0 },                                                         // 29-30
					// 31-36: Grail inverted (opposite side, stop/target swapped) of variants 1, 2, 4, 5, 7, 9
			{ +1, 1,   2, 0.1,  0.3, 0, 1 }, { -1, 1,   2, 0.1,  0.3, 0, 1 }, { -1, 2,   2, 0.1,  0.3, 0, 1 },
			{ +1, 1,   3, 0.1,  0.3, 0, 1 }, { +1, 2,   3, 0.1,  0.3, 0, 1 }, { +1, 1.5, 3, 0.1,  0.3, 0, 1 },
			// 37-48: other TO Method modules, 1R, long / short: 1 trampoline, 2 engulfing at band, 3 squeeze dot,
			//        4 reversal volume pattern, 5 Little Rizzy touch-and-reverse, 6 Little Rizzy new setup
			{ +1, 1, 0, 0.1, 0.3, 1, 0 }, { -1, 1, 0, 0.1, 0.3, 1, 0 }, { +1, 1, 0, 0.1, 0.3, 2, 0 }, { -1, 1, 0, 0.1, 0.3, 2, 0 },
			{ +1, 1, 0, 0.1, 0.3, 3, 0 }, { -1, 1, 0, 0.1, 0.3, 3, 0 }, { +1, 1, 0, 0.1, 0.3, 4, 0 }, { -1, 1, 0, 0.1, 0.3, 4, 0 },
			{ +1, 1, 0, 0.1, 0.3, 5, 0 }, { -1, 1, 0, 0.1, 0.3, 5, 0 }, { +1, 1, 0, 0.1, 0.3, 6, 0 }, { -1, 1, 0, 0.1, 0.3, 6, 0 },
			// 49-60: the same modules at 2R
			{ +1, 2, 0, 0.1, 0.3, 1, 0 }, { -1, 2, 0, 0.1, 0.3, 1, 0 }, { +1, 2, 0, 0.1, 0.3, 2, 0 }, { -1, 2, 0, 0.1, 0.3, 2, 0 },
			{ +1, 2, 0, 0.1, 0.3, 3, 0 }, { -1, 2, 0, 0.1, 0.3, 3, 0 }, { +1, 2, 0, 0.1, 0.3, 4, 0 }, { -1, 2, 0, 0.1, 0.3, 4, 0 },
			{ +1, 2, 0, 0.1, 0.3, 5, 0 }, { -1, 2, 0, 0.1, 0.3, 5, 0 }, { +1, 2, 0, 0.1, 0.3, 6, 0 }, { -1, 2, 0, 0.1, 0.3, 6, 0 },
		};

		private static string SourceCode(int src)
		{
			switch (src) { case 1: return "TR"; case 2: return "EN"; case 3: return "SQ"; case 4: return "VOL"; case 5: return "RZR"; case 6: return "RZS"; case 7: return "ZR"; default: return "GR"; }
		}

		// Signal of the selected module: >0 buy (Grail: score), <0 sell, 0 none.
		private double CurrentSignal()
		{
			switch (SignalSource)
			{
				case 1: return tom.TrampolineSignal[0];
				case 2: return tom.EngulfSignal[0];
				case 3: return tom.SqueezeSignal[0];
				case 4: return tom.VolPatternSignal[0];
				case 5: return tom.RizzyReversalSignal[0];
				case 6: return tom.RizzySetupSignal[0];
				case 7: return tom.ZReEntry[0];
				default: return tom.GrailSignal[0];
			}
		}

		private void ApplyVariant()
		{
			if (Variant <= 0) return;
			int i = Math.Min(Variant, VariantGrid.GetLength(0)) - 1;
			int dir = (int)VariantGrid[i, 0];
			TradeLongs = dir > 0; TradeShorts = dir < 0;
			TargetR = VariantGrid[i, 1]; MinScore = Math.Max(1, (int)VariantGrid[i, 2]);
			StopBuffer = VariantGrid[i, 3]; MinRisk = VariantGrid[i, 4];
			SignalSource = (int)VariantGrid[i, 5]; Invert = VariantGrid[i, 6] > 0;
			if (string.IsNullOrEmpty(JournalTag))
				JournalTag = SignalSource == 0
					? string.Format(CultureInfo.InvariantCulture, "v{0:00}-{1}-{2:0.#}R-s{3}-b{4:0.##}-m{5:0.##}",
						i + 1, dir > 0 ? "L" : "S", TargetR, MinScore, StopBuffer, MinRisk) + (Invert ? "-INV" : "")
					: string.Format(CultureInfo.InvariantCulture, "v{0:00}-{1}-{2}-{3:0.#}R-b{4:0.##}-m{5:0.##}",
						i + 1, SourceCode(SignalSource), dir > 0 ? "L" : "S", TargetR, StopBuffer, MinRisk) + (Invert ? "-INV" : "");
		}

		private static string Q(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
		private static string F(double v, string fmt = "0.########") { return double.IsNaN(v) ? "" : v.ToString(fmt, CultureInfo.InvariantCulture); }

		public static string JournalHeader =
			"run_id,source,mode,account,strategy,instrument,bars,target_r,min_score,tag,side,qty,score,signal_time,entry_time,exit_time,minutes,"
			+ "signal_close,entry,stop,target,exit,exit_reason,risk_ticks,pnl_ticks,pnl_usd,fees_usd,net_usd,r,mae_ticks,mfe_ticks,atr,notes";

		private void AppendJournal()
		{
			try
			{
				double tick = Instrument.MasterInstrument.TickSize;
				double pv = Instrument.MasterInstrument.PointValue;
				int qty = Math.Min(jOpenQty, jExitQty);
				double entry = jEntryValue / jOpenQty, exit = jExitValue / jExitQty;
				double pnlPts = (exit - entry) * jDir;
				double net = pnlPts * pv * qty;                    // gross P&L in currency
				double fees = jComm;
				double netAfterFees = net - fees;
				double riskTicks = Math.Abs(entry - sigStop) / tick;
				double riskUsd = riskTicks * tick * pv * qty;
				double r = riskUsd > 0 ? net / riskUsd : double.NaN;
				double mfe = (jDir > 0 ? jHi - entry : entry - jLo) / tick;
				double mae = (jDir > 0 ? entry - jLo : jHi - entry) / tick;
				string acct = Account != null ? Account.Name : "";
				string mode = State == State.Historical ? "BACKTEST" : acct.StartsWith("Playback", StringComparison.OrdinalIgnoreCase) ? "PLAYBACK"
					: acct.StartsWith("Sim", StringComparison.OrdinalIgnoreCase) ? "SIM" : "LIVE";
				string bars = BarsPeriod.Value + " " + BarsPeriod.BarsPeriodType;
				string line = string.Join(",", new[] {
					runId, "strategy", mode, Q(acct), Q(Name), Q(Instrument.FullName), Q(bars), F(Invert && TargetR > 0 ? 1.0 / TargetR : TargetR, "0.##"), MinScore.ToString(CultureInfo.InvariantCulture), Q(JournalTag),
					jDir > 0 ? "long" : "short", qty.ToString(CultureInfo.InvariantCulture), sigScore.ToString(CultureInfo.InvariantCulture),
					sigTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), jEntryTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
					jExitTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), F((jExitTime - jEntryTime).TotalMinutes, "0.0"),
					F(sigClose), F(entry), F(sigStop), F(tradeTarget), F(exit), Q(jExitName), F(riskTicks, "0.#"),
					F(pnlPts / tick, "0.#"), F(net, "0.00"), F(fees, "0.00"), F(netAfterFees, "0.00"), F(r, "0.000"),
					F(mae, "0.#"), F(mfe, "0.#"), F(sigAtr, "0.####"), Q("") });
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
		[Display(Name = "Variant (0 = manual, 1-60 = preset grid)", Order = 0, GroupName = "1. Test")]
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

		[NinjaScriptProperty, Range(0, 7)]
		[Display(Name = "Signal source (0 Grail, 1 Trampoline, 2 Engulfing, 3 Squeeze, 4 Volume pattern, 5 Rizzy reversal, 6 Rizzy setup, 7 Z-Score re-entry)", Order = 10, GroupName = "1. Test")]
		public int SignalSource { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "Invert (trade the opposite side, stop/target distances swapped)", Order = 9, GroupName = "1. Test")]
		public bool Invert { get; set; }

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
