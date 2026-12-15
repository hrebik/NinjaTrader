// TOMJournal — standalone trading journal for the ADITRADYTOMETHOD module, modelled on the Nemesis /
// BookDepthIQ journal (JournalAnalytics + JournalWindow): fee-inclusive round trips, net P&L, win rate,
// profit factor, expectancy, max drawdown, streaks, per-trade Sharpe / Sortino (>= 20 trades), average
// duration, P&L by instrument / setup (score) / target R, cumulative P&L curve with drawdown shading.
//
// Sources
//  1) Documents\NinjaTrader 8\TOMJournal\tom-journal.csv — written by the TOMGrailTester strategy
//     (Strategy Analyzer backtests, Market Replay / Playback, Sim, Live).
//  2) Optional recorder: listens to the executions of one account on this chart's instrument (manual or
//     ATM trades taken in Market Replay / Sim / Live), rebuilds the round trip and appends it to the same
//     file, tagged with the Grail score that was active at entry.
//
// The indicator never places or modifies orders.
#region Using declarations
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Xml.Serialization;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Chart;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.Strategies;
using DX = SharpDX;
using D2D = SharpDX.Direct2D1;
using DW = SharpDX.DirectWrite;
#endregion

public enum TOMJournalMode { All, Backtest, Playback, Sim, Live }
public enum TOMJournalRunFilter { LatestRun, AllRuns }
public enum TOMJournalCorner { TopLeft, TopRight, BottomLeft, BottomRight }

namespace NinjaTrader.NinjaScript.Indicators
{
	public class TOMJournal : Indicator
	{
		private sealed class JTrade
		{
			public string RunId, Mode, Account, Instrument, Bars, Setup, ExitReason, Tag;
			public double TargetR, Entry, Exit, Stop, Target, NetUsd, FeesUsd, R = double.NaN, Minutes;
			public int Score, Qty; public bool Long;
			public DateTime EntryTime, ExitTime;
		}
		private sealed class Perf
		{
			public int Count, Wins, Losses, Longs, Shorts, WinStreak, LossStreak;
			public double Net, Fees, MaxDD, LargestWin, LargestLoss, AvgMinutes;
			public double WinRate = double.NaN, PF = double.NaN, Expectancy = double.NaN, Sharpe = double.NaN, Sortino = double.NaN, AvgR = double.NaN;
			public List<double> Equity = new List<double> { 0 };
		}
		// recorder state
		private sealed class OpenRt { public bool Long; public int Qty; public double AvgEntry, Fees, ExitValue; public int ExitQty; public DateTime Open; public int Score; }

		private readonly object sync = new object();
		private List<JTrade> trades = new List<JTrade>();
		private DateTime fileStamp = DateTime.MinValue;
		private long fileLen = -1;
		private DateTime lastPoll = DateTime.MinValue;
		private Perf perf = new Perf();
		private string groupsText = "";
		private Account account;
		private OpenRt open;
		private ADITRADYTOMETHOD tom;
		private int lastScore; private DateTime lastScoreTime = DateTime.MinValue;

		private D2D.SolidColorBrush dxBg, dxText, dxMuted, dxPos, dxNeg, dxEdge, dxDd;
		private DW.TextFormat tfBody, tfHead;

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Name = "TOMJournal";
				Description = "Trading journal for the ADITRADYTOMETHOD module (Nemesis/BookDepthIQ-style analytics). Reads the TOM journal CSV and can record account round trips.";
				Calculate = Calculate.OnBarClose;
				IsOverlay = true;
				DisplayInDataBox = false;
				DrawOnPricePanel = true;
				PaintPriceMarkers = false;
				IsSuspendedWhileInactive = false;
				ScaleJustification = ScaleJustification.Right;

				Mode = TOMJournalMode.All;
				RunFilter = TOMJournalRunFilter.LatestRun;
				OnlyThisInstrument = true;
				TargetRFilter = 0;
				Corner = TOMJournalCorner.TopLeft;
				PanelWidth = 430;
				FontSize = 12;
				ShowCurve = true;
				ShowTradesOnChart = true;
				RecordAccount = false;
				AccountName = "Playback101";
				RecordSetupLabel = "Manual";
				PollSeconds = 3;
			}
			else if (State == State.DataLoaded)
			{
				tom = ADITRADYTOMETHOD();
				tom.EnableAlerts = false; tom.ShowCloud = false; tom.ShowRizzy = false; tom.ShowVolPatterns = false;
				tom.ShowEngulf = false; tom.ShowSierraTramp = false; tom.ShowSierraSqueeze = false; tom.ShowZScore = false;
				Reload(true);
			}
			else if (State == State.Realtime)
			{
				if (RecordAccount) Subscribe();
			}
			else if (State == State.Terminated)
			{
				if (account != null) { account.ExecutionUpdate -= OnAccountExecution; account = null; }
				DisposeDx();
			}
		}

		protected override void OnBarUpdate()
		{
			// keep the last Grail score so manual trades can be tagged with the signal that triggered them
			double s = tom.GrailSignal[0];
			if (s != 0) { lastScore = (int)Math.Round(s); lastScoreTime = Time[0]; }
			if (State == State.Realtime && (DateTime.Now - lastPoll).TotalSeconds >= PollSeconds) { lastPoll = DateTime.Now; if (Reload(false)) ForceRefresh(); }
		}

		#region Loading and analytics
		private bool Reload(bool force)
		{
			try
			{
				string path = TomJournalFile.PathCsv;
				if (!File.Exists(path)) { lock (sync) { trades = new List<JTrade>(); perf = Compute(trades); groupsText = ""; } return false; }
				var fi = new FileInfo(path);
				if (!force && fi.LastWriteTimeUtc == fileStamp && fi.Length == fileLen) return false;
				fileStamp = fi.LastWriteTimeUtc; fileLen = fi.Length;
				string[] lines;
				using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
				using (var sr = new StreamReader(fs)) lines = sr.ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
				if (lines.Length < 2) return false;
				var head = SplitCsv(lines[0].TrimEnd('\r'));
				var ix = new Dictionary<string, int>();
				for (int i = 0; i < head.Count; i++) ix[head[i].Trim()] = i;
				var all = new List<JTrade>();
				for (int n = 1; n < lines.Length; n++)
				{
					var c = SplitCsv(lines[n].TrimEnd('\r'));
					Func<string, string> g = k => ix.ContainsKey(k) && ix[k] < c.Count ? c[ix[k]] : "";
					var t = new JTrade
					{
						RunId = g("run_id"), Mode = g("mode"), Account = g("account"), Instrument = g("instrument"), Bars = g("bars"),
						Tag = g("tag"), ExitReason = g("exit_reason"), Long = g("side") == "long",
						TargetR = D(g("target_r")), Entry = D(g("entry")), Exit = D(g("exit")), Stop = D(g("stop")), Target = D(g("target")),
						NetUsd = D(g("net_usd")), FeesUsd = D(g("fees_usd")), R = D(g("r")), Minutes = D(g("minutes")),
						Score = (int)D(g("score")), Qty = (int)D(g("qty")),
						EntryTime = T(g("entry_time")), ExitTime = T(g("exit_time"))
					};
					if (double.IsNaN(t.NetUsd)) continue;
					t.Setup = (g("source") == "strategy" ? "Grail S" + t.Score : (string.IsNullOrEmpty(t.Tag) ? "Manual" : t.Tag) + (t.Score != 0 ? " S" + Math.Abs(t.Score) : ""))
						+ (double.IsNaN(t.TargetR) || t.TargetR <= 0 ? "" : " · " + t.TargetR.ToString("0.#", CultureInfo.InvariantCulture) + "R");
					all.Add(t);
				}
				IEnumerable<JTrade> q = all;
				if (Mode != TOMJournalMode.All) { string m = Mode.ToString().ToUpperInvariant(); q = q.Where(t => t.Mode == m); }
				if (OnlyThisInstrument && Instrument != null) { string mi = Instrument.MasterInstrument.Name; q = q.Where(t => t.Instrument.StartsWith(mi + " ", StringComparison.OrdinalIgnoreCase) || t.Instrument == mi); }
				if (TargetRFilter > 0) q = q.Where(t => Math.Abs(t.TargetR - TargetRFilter) < 1e-6);
				var list = q.OrderBy(t => t.ExitTime).ToList();
				if (RunFilter == TOMJournalRunFilter.LatestRun && list.Count > 0)
				{
					string latest = list.Select(t => t.RunId).Where(r => !string.IsNullOrEmpty(r)).OrderBy(r => r, StringComparer.Ordinal).LastOrDefault();
					if (latest != null) list = list.Where(t => t.RunId == latest || string.IsNullOrEmpty(t.RunId)).ToList();
				}
				var p = Compute(list);
				var sb = new StringBuilder();
				Group(sb, "BY SETUP", list.GroupBy(t => t.Setup));
				if (!OnlyThisInstrument) Group(sb, "BY INSTRUMENT", list.GroupBy(t => t.Instrument));
				Group(sb, "BY SIDE", list.GroupBy(t => t.Long ? "LONG" : "SHORT"));
				lock (sync) { trades = list; perf = p; groupsText = sb.ToString(); }
				return true;
			}
			catch (Exception e) { Print("TOMJournal: load failed: " + e.Message); return false; }
		}

		private static void Group(StringBuilder sb, string title, IEnumerable<IGrouping<string, JTrade>> groups)
		{
			sb.Append(title).Append('\n');
			foreach (var g in groups.OrderByDescending(x => x.Sum(t => t.NetUsd)))
			{
				int n = g.Count(); int w = g.Count(t => t.NetUsd > 0);
				sb.Append("  ").Append(g.Key).Append("  ·  ").Append(n).Append(" tr  ·  WR ").Append(n > 0 ? (100.0 * w / n).ToString("0", CultureInfo.InvariantCulture) : "—")
				  .Append("%  ·  ").Append(Usd(g.Sum(t => t.NetUsd))).Append('\n');
			}
		}

		// Same definitions as BookDepthIQ.Core.JournalAnalytics.Compute (net after fees, trades in close order).
		private static Perf Compute(List<JTrade> list)
		{
			var p = new Perf();
			p.Count = list.Count;
			if (list.Count == 0) return p;
			double equity = 0, peak = 0, profit = 0, loss = 0; int ws = 0, ls = 0;
			foreach (var t in list)
			{
				double x = t.NetUsd;
				if (x > 0) { p.Wins++; profit += x; } else if (x < 0) { p.Losses++; loss -= x; }
				if (t.Long) p.Longs++; else p.Shorts++;
				equity += x; peak = Math.Max(peak, equity); p.MaxDD = Math.Max(p.MaxDD, peak - equity); p.Equity.Add(equity);
				ws = x > 0 ? ws + 1 : 0; ls = x < 0 ? ls + 1 : 0;
				p.WinStreak = Math.Max(p.WinStreak, ws); p.LossStreak = Math.Max(p.LossStreak, ls);
				p.Fees += double.IsNaN(t.FeesUsd) ? 0 : t.FeesUsd;
			}
			p.Net = equity;
			p.WinRate = (double)p.Wins / p.Count;
			p.PF = loss > 0 ? profit / loss : double.NaN;
			p.Expectancy = equity / p.Count;
			p.LargestWin = list.Max(t => t.NetUsd) > 0 ? list.Max(t => t.NetUsd) : 0;
			p.LargestLoss = list.Min(t => t.NetUsd) < 0 ? list.Min(t => t.NetUsd) : 0;
			p.AvgMinutes = list.Average(t => double.IsNaN(t.Minutes) ? Math.Max(0, (t.ExitTime - t.EntryTime).TotalMinutes) : t.Minutes);
			var rs = list.Where(t => !double.IsNaN(t.R)).Select(t => t.R).ToList();
			if (rs.Count > 0) p.AvgR = rs.Average();
			if (list.Count >= 20)
			{
				double mean = p.Expectancy;
				double sd = Math.Sqrt(list.Sum(t => Math.Pow(t.NetUsd - mean, 2)) / (list.Count - 1));
				var losers = list.Where(t => t.NetUsd < 0).ToList();
				double down = losers.Count >= 2 ? Math.Sqrt(losers.Average(t => t.NetUsd * t.NetUsd)) : 0;
				if (sd > 0) p.Sharpe = mean / sd;
				if (down > 0) p.Sortino = mean / down;
			}
			return p;
		}

		private static List<string> SplitCsv(string line)
		{
			var res = new List<string>(); var sb = new StringBuilder(); bool q = false;
			for (int i = 0; i < line.Length; i++)
			{
				char ch = line[i];
				if (q) { if (ch == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(ch); }
				else if (ch == '"') q = true;
				else if (ch == ',') { res.Add(sb.ToString()); sb.Clear(); }
				else sb.Append(ch);
			}
			res.Add(sb.ToString()); return res;
		}
		private static double D(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
		private static DateTime T(string s) { DateTime v; return DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out v) ? v : DateTime.MinValue; }
		private static string Usd(double v) { return double.IsNaN(v) ? "—" : (v < 0 ? "-$" : "$") + Math.Abs(v).ToString("N2", CultureInfo.InvariantCulture); }
		private static string N(double v, string f) { return double.IsNaN(v) ? "—" : v.ToString(f, CultureInfo.InvariantCulture); }
		#endregion

		#region Account recorder
		private void Subscribe()
		{
			lock (Account.All)
				account = Account.All.FirstOrDefault(a => a.Name == AccountName);
			if (account == null) { Print("TOMJournal: account '" + AccountName + "' not found — recorder off."); return; }
			account.ExecutionUpdate += OnAccountExecution;
		}

		private void OnAccountExecution(object sender, ExecutionEventArgs e)
		{
			try
			{
				Execution x = e.Execution;
				if (x == null || x.Instrument == null || Instrument == null || x.Instrument.FullName != Instrument.FullName) return;
				bool buy = x.Order != null ? x.Order.IsLong : x.MarketPosition == MarketPosition.Long;
				int qty = x.Quantity; double px = x.Price; double fee = x.Commission;
				string line = null;
				lock (sync)
				{
					if (open == null)
					{
						open = new OpenRt { Long = buy, Qty = qty, AvgEntry = px, Fees = fee, Open = x.Time,
							Score = (x.Time - lastScoreTime).TotalMinutes <= 15 ? lastScore : 0 };
						return;
					}
					open.Fees += fee;
					if (buy == open.Long)
					{
						open.AvgEntry = (open.AvgEntry * open.Qty + px * qty) / (open.Qty + qty); open.Qty += qty; return;
					}
					open.ExitValue += px * qty; open.ExitQty += qty;
					if (open.ExitQty < open.Qty) return;
					double exitAvg = open.ExitValue / open.ExitQty;
					int dir = open.Long ? 1 : -1;
					double pv = Instrument.MasterInstrument.PointValue, tick = Instrument.MasterInstrument.TickSize;
					double gross = dir * (exitAvg - open.AvgEntry) * pv * open.Qty;
					string mode = AccountName.StartsWith("Playback", StringComparison.OrdinalIgnoreCase) ? "PLAYBACK"
						: AccountName.StartsWith("Sim", StringComparison.OrdinalIgnoreCase) ? "SIM" : "LIVE";
					Func<double, string, string> f = (v, fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);
					Func<string, string> qt = s => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
					line = string.Join(",", new[] {
						"rec-" + open.Open.ToString("yyyyMMdd", CultureInfo.InvariantCulture), "recorder", mode, qt(AccountName), qt(""), qt(Instrument.FullName),
						qt(BarsPeriod.Value + " " + BarsPeriod.BarsPeriodType), "", "", qt(RecordSetupLabel), open.Long ? "long" : "short", open.Qty.ToString(CultureInfo.InvariantCulture),
						Math.Abs(open.Score).ToString(CultureInfo.InvariantCulture), "", open.Open.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
						x.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), f((x.Time - open.Open).TotalMinutes, "0.0"),
						"", f(open.AvgEntry, "0.########"), "", "", f(exitAvg, "0.########"), qt(x.Order != null ? x.Order.Name : ""), "",
						f(dir * (exitAvg - open.AvgEntry) / tick, "0.#"), f(gross, "0.00"), f(open.Fees, "0.00"), f(gross - open.Fees, "0.00"), "", "", "", "", qt("") });
					// note: net_usd column = gross - fees for recorder rows
					int extra = open.ExitQty - open.Qty;
					open = null;
					if (extra > 0) open = new OpenRt { Long = buy, Qty = extra, AvgEntry = px, Fees = 0, Open = x.Time, Score = 0 };
				}
				if (line != null) { TomJournalFile.Append(line); fileStamp = DateTime.MinValue; }
			}
			catch (Exception ex) { Print("TOMJournal recorder: " + ex.Message); }
		}
		#endregion

		#region Rendering
		public override void OnRenderTargetChanged()
		{
			DisposeDx();
			if (RenderTarget == null) return;
			dxBg = new D2D.SolidColorBrush(RenderTarget, new DX.Color4(0.06f, 0.07f, 0.09f, 0.88f));
			dxText = new D2D.SolidColorBrush(RenderTarget, new DX.Color4(0.90f, 0.92f, 0.95f, 1f));
			dxMuted = new D2D.SolidColorBrush(RenderTarget, new DX.Color4(0.60f, 0.64f, 0.70f, 1f));
			dxPos = new D2D.SolidColorBrush(RenderTarget, new DX.Color4(0.20f, 0.85f, 0.55f, 1f));
			dxNeg = new D2D.SolidColorBrush(RenderTarget, new DX.Color4(1.00f, 0.36f, 0.42f, 1f));
			dxEdge = new D2D.SolidColorBrush(RenderTarget, new DX.Color4(0.30f, 0.33f, 0.38f, 1f));
			dxDd = new D2D.SolidColorBrush(RenderTarget, new DX.Color4(1.00f, 0.36f, 0.42f, 0.30f));
			tfBody = new DW.TextFormat(NinjaTrader.Core.Globals.DirectWriteFactory, "Consolas", FontSize);
			tfHead = new DW.TextFormat(NinjaTrader.Core.Globals.DirectWriteFactory, "Segoe UI", DW.FontWeight.SemiBold, DW.FontStyle.Normal, FontSize + 3);
		}

		private void DisposeDx()
		{
			foreach (var b in new DX.ComObject[] { dxBg, dxText, dxMuted, dxPos, dxNeg, dxEdge, dxDd, tfBody, tfHead }) if (b != null && !b.IsDisposed) b.Dispose();
			dxBg = dxText = dxMuted = dxPos = dxNeg = dxEdge = dxDd = null; tfBody = tfHead = null;
		}

		protected override void OnRender(ChartControl chartControl, ChartScale chartScale)
		{
			base.OnRender(chartControl, chartScale);
			if (RenderTarget == null || ChartPanel == null) return;
			if (dxBg == null) OnRenderTargetChanged();
			Perf p; List<JTrade> list; string groups;
			lock (sync) { p = perf; list = trades; groups = groupsText; }

			if (ShowTradesOnChart) DrawTrades(chartControl, chartScale, list);

			var sb = new StringBuilder();
			sb.Append("TRADES ").Append(p.Count).Append("   W ").Append(p.Wins).Append(" / L ").Append(p.Losses)
			  .Append("   LONG ").Append(p.Longs).Append(" / SHORT ").Append(p.Shorts).Append('\n');
			sb.Append("NET P&L ").Append(Usd(p.Net)).Append("   FEES ").Append(Usd(p.Fees)).Append('\n');
			sb.Append("WIN RATE ").Append(double.IsNaN(p.WinRate) ? "—" : (100 * p.WinRate).ToString("0.0", CultureInfo.InvariantCulture) + "%")
			  .Append("   PF ").Append(N(p.PF, "0.00")).Append("   AVG R ").Append(N(p.AvgR, "0.00")).Append('\n');
			sb.Append("EXPECTANCY ").Append(Usd(p.Expectancy)).Append("   MAX DD ").Append(Usd(p.MaxDD)).Append('\n');
			sb.Append("STREAKS ").Append(p.WinStreak).Append(" W / ").Append(p.LossStreak).Append(" L   AVG ").Append(p.AvgMinutes.ToString("0.0", CultureInfo.InvariantCulture)).Append(" min\n");
			sb.Append("LARGEST ").Append(Usd(p.LargestWin)).Append(" / ").Append(Usd(p.LargestLoss)).Append('\n');
			sb.Append("SHARPE ").Append(N(p.Sharpe, "0.00")).Append("   SORTINO ").Append(N(p.Sortino, "0.00")).Append("  (per trade, >=20)\n\n");
			sb.Append(groups);
			if (p.Count == 0) sb.Append("No trades yet. Run TOMGrailTester or enable the account recorder.\n");

			float w = PanelWidth, pad = 10;
			string title = "TOM JOURNAL · " + Mode.ToString().ToUpperInvariant() + (TargetRFilter > 0 ? " · " + TargetRFilter.ToString("0.#", CultureInfo.InvariantCulture) + "R" : "")
				+ (RunFilter == TOMJournalRunFilter.LatestRun ? " · latest run" : " · all runs");
			using (var head = new DW.TextLayout(NinjaTrader.Core.Globals.DirectWriteFactory, title, tfHead, w - 2 * pad, 40))
			using (var body = new DW.TextLayout(NinjaTrader.Core.Globals.DirectWriteFactory, sb.ToString(), tfBody, w - 2 * pad, 2000))
			{
				float curveH = ShowCurve && p.Equity.Count > 2 ? 110 : 0;
				float h = pad + head.Metrics.Height + 6 + curveH + (curveH > 0 ? 8 : 0) + body.Metrics.Height + pad;
				float x = Corner == TOMJournalCorner.TopLeft || Corner == TOMJournalCorner.BottomLeft ? ChartPanel.X + 8 : ChartPanel.X + ChartPanel.W - w - 70;
				float y = Corner == TOMJournalCorner.TopLeft || Corner == TOMJournalCorner.TopRight ? ChartPanel.Y + 8 : ChartPanel.Y + ChartPanel.H - h - 8;
				var rect = new DX.RectangleF(x, y, w, h);
				RenderTarget.FillRectangle(rect, dxBg);
				RenderTarget.DrawRectangle(rect, dxEdge, 1f);
				RenderTarget.DrawTextLayout(new DX.Vector2(x + pad, y + pad), head, p.Net >= 0 ? (D2D.Brush)dxPos : dxNeg);
				float cy = y + pad + head.Metrics.Height + 6;
				if (curveH > 0) { DrawCurve(new DX.RectangleF(x + pad, cy, w - 2 * pad, curveH), p.Equity); cy += curveH + 8; }
				RenderTarget.DrawTextLayout(new DX.Vector2(x + pad, cy), body, dxText);
			}
		}

		private void DrawCurve(DX.RectangleF r, List<double> eq)
		{
			double lo = Math.Min(0, eq.Min()), hi = Math.Max(0, eq.Max()), span = Math.Max(1e-9, hi - lo);
			Func<int, double, DX.Vector2> at = (i, v) => new DX.Vector2(r.X + i * r.Width / Math.Max(1, eq.Count - 1), (float)(r.Bottom - (v - lo) / span * r.Height));
			RenderTarget.DrawRectangle(r, dxEdge, 0.5f);
			RenderTarget.DrawLine(at(0, 0), at(eq.Count - 1, 0), dxMuted, 0.5f);
			double peak = 0;
			var lineBrush = eq[eq.Count - 1] >= 0 ? dxPos : dxNeg;
			for (int i = 1; i < eq.Count; i++)
			{
				peak = Math.Max(peak, eq[i - 1]); double np = Math.Max(peak, eq[i]);
				if (np > eq[i]) RenderTarget.DrawLine(at(i, eq[i]), at(i, np), dxDd, 1f);
				RenderTarget.DrawLine(at(i - 1, eq[i - 1]), at(i, eq[i]), lineBrush, 1.6f);
			}
		}

		private void DrawTrades(ChartControl cc, ChartScale cs, List<JTrade> list)
		{
			if (ChartBars == null || ChartBars.Count == 0 || list.Count == 0) return;
			DateTime from = ChartBars.GetTimeByBarIdx(cc, ChartBars.FromIndex), to = ChartBars.GetTimeByBarIdx(cc, ChartBars.ToIndex);
			string mi = Instrument.MasterInstrument.Name;
			foreach (var t in list)
			{
				if (t.ExitTime < from || t.EntryTime > to || !t.Instrument.StartsWith(mi, StringComparison.OrdinalIgnoreCase)) continue;
				float x1 = cc.GetXByTime(t.EntryTime), x2 = cc.GetXByTime(t.ExitTime);
				float y1 = cs.GetYByValue(t.Entry), y2 = cs.GetYByValue(t.Exit);
				var b = t.NetUsd >= 0 ? dxPos : dxNeg;
				RenderTarget.DrawLine(new DX.Vector2(x1, y1), new DX.Vector2(x2, y2), b, 1.5f);
				RenderTarget.FillEllipse(new D2D.Ellipse(new DX.Vector2(x1, y1), 3, 3), t.Long ? dxPos : dxNeg);
				RenderTarget.DrawEllipse(new D2D.Ellipse(new DX.Vector2(x2, y2), 3, 3), b, 1f);
				if (!double.IsNaN(t.Stop)) RenderTarget.DrawLine(new DX.Vector2(x1, cs.GetYByValue(t.Stop)), new DX.Vector2(x2, cs.GetYByValue(t.Stop)), dxDd, 1f);
			}
		}
		#endregion

		#region Properties
		[Display(Name = "Mode", Order = 1, GroupName = "1. Filter")] public TOMJournalMode Mode { get; set; }
		[Display(Name = "Runs", Order = 2, GroupName = "1. Filter")] public TOMJournalRunFilter RunFilter { get; set; }
		[Display(Name = "Only this chart's instrument", Order = 3, GroupName = "1. Filter")] public bool OnlyThisInstrument { get; set; }
		[Range(0, 10), Display(Name = "Target R filter (0 = all)", Order = 4, GroupName = "1. Filter")] public double TargetRFilter { get; set; }

		[Display(Name = "Panel corner", Order = 1, GroupName = "2. Display")] public TOMJournalCorner Corner { get; set; }
		[Range(260, 900), Display(Name = "Panel width (px)", Order = 2, GroupName = "2. Display")] public int PanelWidth { get; set; }
		[Range(8, 20), Display(Name = "Font size", Order = 3, GroupName = "2. Display")] public int FontSize { get; set; }
		[Display(Name = "Show P&L curve", Order = 4, GroupName = "2. Display")] public bool ShowCurve { get; set; }
		[Display(Name = "Show trades on chart", Order = 5, GroupName = "2. Display")] public bool ShowTradesOnChart { get; set; }

		[Display(Name = "Record account round trips", Description = "Append every round trip of this account on this instrument to the TOM journal (Market Replay / Sim / Live).", Order = 1, GroupName = "3. Recorder")]
		public bool RecordAccount { get; set; }
		[Display(Name = "Account name", Order = 2, GroupName = "3. Recorder")] public string AccountName { get; set; }
		[Display(Name = "Setup label", Order = 3, GroupName = "3. Recorder")] public string RecordSetupLabel { get; set; }
		[Range(1, 60), Display(Name = "File poll (s)", Order = 4, GroupName = "3. Recorder")] public int PollSeconds { get; set; }
		#endregion
	}
}
