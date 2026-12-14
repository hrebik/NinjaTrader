# ADITRADYTOMETHOD Lab — instalace, testování R:R a TOM Journal

Fork: `hrebik/NinjaTrader`, větev `tom-method-lab`. Zdroj: `TraderOracle/NinjaTrader/Campervanseth/ADITRADYTOMETHOD.zip`.

## 1. Co je v ZIPu

ZIP obsahuje **jediný soubor**: indikátor `Indicators/ADITRADYTOMETHOD.cs` (export z NT 8.1.8.3). Je to „TO Method v4“,
port studie ze Sierra Chart. Strategie v balíku není.

Moduly indikátoru:

| Modul | Co dělá | Dá se měřit s R:R? |
|---|---|---|
| **Reversal Grail** | skórovaný reverzní signál BUY / SELL / BUY+ / SELL+ (skóre 1–4), sám počítá stop a target | **ano**: exportuje `GrailSignal` |
| Little Rizzy | trendové linie z pivotů, cíle, „touch-and-reverse“ šipky | jen stav `RizzyState` (+1/−1/0), bez stopu |
| Volume patterns 1–4 | značky objemových vzorů s RSI filtrem | ne (jen kreslení) |
| TraderOracle trampoline / engulfing / squeeze | značky na grafu | ne (jen kreslení) |
| Resistance cloud | kernelová regrese ± ATR pásma | ne (kontext) |

Exportované série pro strategie: `GrailSignal` (+skóre buy, −skóre sell, 0 nic), `BullScore`, `BearScore`, `RizzyState`.

### Logika signálu Grail (z kódu)

Na close svíčky (Calculate = OnBarClose):

* **BUY** jen když je low svíčky nejnižší za `GrailLookback` (20) barů a neplatí veto: svíčka > 1,6×ATR, climax objem > 2,5× průměru, z-skóre Bollingera < −3.
* Skóre = součet 4 bodů: **P** persistence (TD počítadlo ≥ 6), **D** %B divergence (nižší low s vyšším z-skóre), **Q** tichý objem (< 1,0× průměru), **T** close nad EMA 200.
* Signál, když skóre ≥ `GrailMinScore` (výchozí 3) a od posledního signálu stejné strany uplynulo > 5 barů.
* **Stop** = low − 0,1×ATR(14, Wilder); riziko min. 0,3×ATR. **Target** = close + `GrailTargetR` × riziko (výchozí 1,5R).
* SELL je zrcadlově. Když jedna svíčka trefí stop i target, indikátor počítá stop (konzervativně).

## 2. Soubory v tomto adresáři

| Soubor | Kam do NT8 | Účel |
|---|---|---|
| `Indicators/ADITRADYTOMETHOD.cs` | `bin\Custom\Indicators` | originální indikátor (beze změn) |
| `Strategies/TOMGrailTester.cs` | `bin\Custom\Strategies` | testovací strategie: vstup na Grail signál, SL podle indikátoru, TP = N×R |
| `Indicators/TOMJournal.cs` | `bin\Custom\Indicators` | samostatný journal ve stylu Nemesis / BookDepthIQ |
| `install.ps1` (kopie v `/tom/i.ps1`) | — | stáhne a nainstaluje všechny 3 soubory, existující zazálohuje jako `.bak` |

### Instalace

```powershell
irm https://raw.githubusercontent.com/hrebik/NinjaTrader/tom-method-lab/Campervanseth/ADITRADYTOMETHOD-Lab/install.ps1 | iex
```

Přes Chrome Remote Desktop se ztrácí Shift (velká písmena, `:` `|`), proto existuje varianta psatelná jen malými písmeny:

```powershell
cd \users\jiris\downloads; iwr raw.githubusercontent.com/hrebik/ninjatrader/tom-method-lab/tom/i.ps1 -outfile tom-i.ps1 -usebasicparsing; powershell -ep bypass -file tom-i.ps1
```

Pak v NinjaTraderu: **New → NinjaScript Editor → F5** (kompilace). Stav 12. 12. 2026: soubory jsou nainstalované na Omenu
(`C:\Users\jiris\Documents\NinjaTrader 8\bin\Custom`), kompilace v NT zatím neproběhla.

## 3. TOMGrailTester — jak testuje

* Vstup: market na otevření další svíčky po signálu (`GrailSignal ≠ 0`), 1 pozice najednou, bez otáčení.
* Stop: přesně stop indikátoru (stejný Wilder ATR 14 se SMA seedem jako uvnitř indikátoru).
* Target: **přepočítaný od skutečného fillu**, aby R:R bylo opravdu `TargetR : 1`. Při gapu přes stop okamžitý výstup.
* Volitelně: jen long / jen short, časové okno (HHmmss, čas grafu), max. barů v obchodě, exit na konci session (zapnutý).
* Těžké moduly indikátoru (cloud, Rizzy, volume, engulfing, trampoline) strategie vypíná. Na signál Grail nemají vliv, jen zrychlí test.
* Každý uzavřený obchod zapíše do `Documents\NinjaTrader 8\TOMJournal\tom-journal.csv` (zámek proti souběhu iterací v Analyzeru).

Parametry: `Target (R multiple)`, `Minimum Grail score`, `Trade longs/shorts`, `Contracts`, `Stop buffer`, `Minimum risk`,
`Max bars in trade`, `Use time filter / Start / End`, `Write TOM journal`, `Journal tag`.

### Testovací plán (NQ, ES, RTY × RR 1:1 a 1:2)

1. Strategy Analyzer → Strategy `TOMGrailTester`, Instrument `NQ 03-27` (pak `ES 03-27`, `RTY 03-27`), kontinuální merge podle nastavení NT.
2. Data series: 1 Minute (doplňkově 5 Minute), období ideálně ≥ 3 měsíce, Order fill resolution **High (1 Tick)**, když jsou tick data, jinak Standard.
3. Commission: šablona NT (u CFD poplatky nulové, viz poznámky), Slippage 0 (a pro kontrolu 1 tick).
4. Běh A: `Target (R multiple) = 1`, běh B: `= 2`. Alternativně jeden běh Optimize nad `TargetR` = 1;2 a `MinScore` = 2;3;4.
5. Výsledky: záložka Summary v Analyzeru + `tom-journal.csv` → TOMJournal (filtr `Target R filter` = 1 / 2).

**Break-even win rate** bez poplatků: RR 1:1 → 50 %, RR 1:2 → 33,3 %. S poplatky o něco výš (NQ ≈ 4,5 USD/RT na kontrakt vs. typické riziko 20–60 ticků).

### Market Replay

Market Replay přehrává v reálném čase (max. zrychlení je omezené), takže na statistiku za měsíce se nehodí. Je ale vhodný
na ověření, že se strategie a journal chovají živě stejně: Connections → Playback, účet `Playback101`, strategie na graf,
v Control Center zapnout. Journal pak zapíše řádky s `mode = PLAYBACK`.
Lokální replay data na Omenu (stav 12. 12.): zjistit přes Tools → Historical Data → Playback. Na druhém PC (desktop-s10go5p) je jen NQ 12-26 z 25.–29. 10. 2026.

## 4. TOMJournal — samostatný journal (podle Nemesis)

### Jak je journal postavený v Nemesis

Nemesis (balík od uživatele „renek“: `NinjaTrader 8` profil + `L2Azimuth-Final`) má journal ve dvou vrstvách:

1. **L2Azimuth** zapisuje `db\L2Azimuth\trade-journal.csv`: každý obchod s kontextem rozhodnutí:
   `UtcStamp, Instrument, Account, TradeNumber, Direction, Quantity, EntryUtc, ExitUtc, EntryPrice, ExitPrice, PnLUsd, PnLTicks, Label, Reason, Engine, Template, MetaDirective, LongProb, ShortProb, NeuralUp, …, TargetTicks, StopTicks`.
2. **BookDepthIQ** (`vendor/BookDepthIQ`, samostatná Avalonia DOM aplikace napojená na NT bridgem) drží round-tripy `JournalTrade`
   (Open, Close, Inst, Account, Long, Qty, Entry, Exit, Stop, RiskUsd, Pnl po poplatcích, FeesUsd, Setup, Notes, StopMode, Expected, SlipTicks, AckMs; `R = Pnl / RiskUsd`)
   v `journal.json` a okno **JournalWindow** ukazuje:
   * prostředí SIM / LIVE / PLAYBACK (podle jména účtu), filtr účtu a instrumentu,
   * pohled CALENDAR (měsíc, denní P&L, timeline dne) a ANALYTICS (TODAY/7D/30D/QTD/YTD/ALL/CUSTOM),
   * metriky `JournalAnalytics.Compute`: Net P&L, Trades, Win rate, Profit factor, Expectancy, Max drawdown, Fees, série výher/proher,
     průměrná délka, Sharpe a Sortino na obchod (až od 20 obchodů, neanualizované), největší výhra/ztráta,
   * kumulativní P&L s vystínovaným drawdownem, Win/Loss/Flat a Long/Short split, P&L podle účtu / instrumentu / setupu,
   * Review/Notes ke každému obchodu, export CSV, reset SIM journalu se zálohou.
   * Obchodní den se překlápí v 17:00 Chicago (CME).

### Co dělá TOMJournal

Samostatný NT8 indikátor (nepotřebuje Nemesis ani BookDepthIQ) se stejnými definicemi metrik:

* **Zdroj 1:** `TOMJournal\tom-journal.csv` od TOMGrailTesteru (backtest / playback / sim / live).
* **Zdroj 2 (volitelně):** „Record account round trips“: poslouchá exekuce zvoleného účtu (výchozí `Playback101`) na instrumentu grafu,
  složí round-trip (průměrná cena, částečné výstupy, poplatky) a připíše ho do stejného CSV. Ručně zadané obchody na Market Replay / Sim
  se tak dostanou do journalu, otagované skóre Grail signálu, který byl aktivní v posledních 15 minutách před vstupem.
* Panel na grafu: TRADES, W/L, LONG/SHORT, NET P&L, FEES, WIN RATE, PF, AVG R, EXPECTANCY, MAX DD, STREAKS, AVG minut, LARGEST, SHARPE/SORTINO,
  rozpad BY SETUP (Grail S3/S4 · 1R/2R), BY INSTRUMENT, BY SIDE, mini-křivka kumulativního P&L s drawdownem.
* Obchody nakreslené přímo v grafu (vstup → výstup, barva podle výsledku, stop čárkovaně).
* Filtry: Mode (All/Backtest/Playback/Sim/Live), Runs (poslední běh / všechny), jen instrument grafu, Target R.
* Nic neobchoduje, jen čte a zapisuje CSV.

### Formát `tom-journal.csv`

`run_id, source (strategy|recorder), mode, account, strategy, instrument, bars, target_r, min_score, tag, side, qty, score, signal_time, entry_time, exit_time, minutes, signal_close, entry, stop, target, exit, exit_reason, risk_ticks, pnl_ticks, pnl_usd, fees_usd, net_usd, r, mae_ticks, mfe_ticks, atr, notes`

Časy jsou v časovém pásmu NinjaTraderu. U řádků strategie je `net_usd` = P&L − commission, `r` = P&L / riziko ve $.

## 5. Testování přes TradingView (Pine port + TradingView MCP)

`pine/TOM_Grail_Tester.pine`: Pine v6 strategie se stejnými pravidly jako NinjaScript (Wilder ATR 14 přes `ta.rma`, EMA se seedem
z prvního close, z-skóre s populační směrodatnou odchylkou, stejné veto, skóre P/D/Q/T, cooldown, vstup na open další svíčky,
stop podle indikátoru, target = TargetR × riziko od fillu, exit na konci session). Vstupy: `Target (R multiple)`, `Minimum Grail score`, long/short, okno vstupů.

**Doporučená cesta: oficiální TradingView MCP** `https://mcp.tradingview.com/mcp` (OAuth s TradingView účtem, plán Essential a vyšší).
Od 16. 11. 2026 má Pine nástroje: `validate_pine_script`, `run_pine_backtest` (report strategie vč. Deep Backtestingu za období),
`create_pine_script` / `update_pine_script` aj. Denní limity volání: Essential 10, Plus 20, Premium 50, Ultimate 500 (s AI předplatným 500).
Celý test (validace + 3 instrumenty × 2 R:R) je zhruba 8–10 volání.

* Claude (claude.ai): Nastavení → Konektory → Přidat vlastní konektor → URL `https://mcp.tradingview.com/mcp` → autorizovat.
* Claude Code: `claude mcp add --transport http mcp-tradingview https://mcp.tradingview.com/mcp`, pak `/mcp` a autorizace.

Testovací matice: `CME_MINI:NQ1!`, `CME_MINI:ES1!`, `CME_MINI:RTY1!` × `Target (R multiple)` 1 a 2, timeframe 1m (případně 5m), MinScore 3.

Komunitní alternativy (ovládají TradingView Desktop přes CDP, ukazují i equity a seznam obchodů): `iliaal/tradingview-mcp`,
`Mochamad-Rizky/tradingview-mcp` (tradingview-desktop-mcp), `tedorigawa001/TradingView-MCP` (`run_backtest_matrix`). Původní
`tradesdontlie/tradingview-mcp` už na GitHubu dostupný není.

Pozor na souběh: na Omenu pracuje agent (Codex) v TradingView na layoutu „QGS Backtest NQ“ přes stejný účet. Desktop bridge
by s ním soupeřil o stejné okno/layout. Oficiální MCP běží na serveru TradingView a layout nemění.

## 6. Stav a známé problémy (14. 12. 2026)

* Omen: NT 8.1.8.4 **bez updatu**; kompilace prošla po náhradě `@` souborů z 8.1.6 (`tom/fixat.ps1`, záloha `Documents\NinjaTrader 8\at-backup-20261213-172417`).
* **Strategie z grafu = pád NT** při 10 instancích (race v `ChartControl`). Spouštět z Control Center → Strategies (viz PROCESS.md §5).
* Playback101 má Initial cash 10 M (5 k nestačilo na marži 10 instancí).
* Journal z `SystemPerformance` na Playbacku nefunguje → recorder z vlastních exekucí (commit 09ef296). Ověřeno: Net v reportu = Realized v NT
  u 6/10 variant na cent, u zbylých rozdíl jen o obchod přenesený z historické části.
* Replay data NQ 12-26 měla mezery (nahrávání běží jen když je NT zapnutý) → 14. 12. doplněno: Simulation připojení + Tools → Historical Data →
  Get Market Replay data, den po dni 15.09.–11.12. (vyžaduje dočasně vypnout *Settings → Market data → Enable market recording for playback*;
  po stažení zase zapnuto). Částečné dny se stažením přepíšou celým dnem. NQ 12-26 je teď kompletní 15.09.–13.12.
* Na historických barech se mimo Strategy Analyzer neobchoduje (commit 9f51e03) – jinak OCO reuse / fantomové obchody při přechodu do realtime.
* Stop/target jako ticky od fillu, bez úprav po fillu (commit 451895e); re-entry ne na stejném baru ani při živých příkazech;
  `RealtimeErrorHandling.IgnoreAllErrors` + odmítnutý příkaz → „Reject flat“. Na Max rychlosti s 10 instancemi NT pořád občas vyhodí
  dialog „OCO ID cannot be reused“ / „stop na špatné straně trhu“, ale journal dlouhého běhu nemá ani jeden „Reject flat“ exit
  (jen Profit target / Stop loss / Exit on session close) → výsledky nejsou zkreslené.
* Volba **Invert** (commit f4c6019): obrácená strana, vzdálenosti stopu a targetu prohozené, tag `-INV`, target_r v journalu = 1/R.
  Ještě nenasazeno na Omenu.
* Druhé PC (`desktop-s10go5p`) má omylem nainstalované 3 soubory z prvního pokusu (neškodné).

## 7. Výsledky

### Stress test 1 — NQ 12-26, 500 tick, Playback 04.–07.11.2026, 10 instancí najednou (Control Center), net po komisích

| Var | Směr | R | Skóre | Obchody | Win % | BE % | Net USD | PF | Avg R |
|---|---|---|---|---|---|---|---|---|---|
| v01 | long | 1 | 2 | 61 | 47,5 | 50 | −1 406 | 0,86 | −0,01 |
| v03 | long | 2 | 2 | 61 | 34,4 | 33,3 | +244 | 1,02 | 0,05 |
| v05 | long | 1 | 3 | 28 | 42,9 | 50 | −1 661 | 0,61 | −0,13 |
| v07 | long | 2 | 3 | 27 | 33,3 | 33,3 | −1 761 | 0,65 | −0,01 |
| v09 | long | 1,5 | 3 | 28 | 42,9 | 40 | −356 | 0,92 | 0,07 |
| v02 | short | 1 | 2 | 54 | 50,0 | 50 | +249 | 1,03 | 0,10 |
| v04 | short | 2 | 2 | 56 | 33,9 | 33,3 | −1 573 | 0,89 | 0,09 |
| v06 | short | 1 | 3 | 24 | 70,8 | 50 | +2 582 | 1,76 | 0,49 |
| v08 | short | 2 | 3 | 25 | 48,0 | 33,3 | +3 726 | 1,72 | 0,44 |
| v10 | short | 1,5 | 3 | 25 | 60,0 | 40 | +2 596 | 1,55 | 0,53 |

* Stabilita: 10 instancí z Control Center bez chyb, výsledky 3 běhů identické (deterministické).
* Shorty se skóre 3 zisková ve všech R, longy ztrátové — ale NQ v tomto úseku silně klesal (~28 180 → ~27 000) a vzorky jsou 24–61 obchodů → **jen orientační**, žádný verdikt ani inverze zatím.
* Další krok: 20 instancí (varianty 11–20), pak delší období (září → prosinec), pak ES a RTY.

### Dlouhý běh — NQ 12-26, 500 tick, Playback 15.09.–13.12.2026 (kompletní replay data), 10 instancí, net po komisích

19 172 obchodů; exity jen Profit target / Stop loss / Exit on session close (žádný „Reject flat“). Běh trval ~9 h na rychlosti Max.

| Var | Směr | R | Skóre | Obchody | Win % | BE % | Net USD | Fees | PF | Avg R | MaxDD | MFE R | MAE R | InvNet* |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| v01 | long | 1 | 2 | 2 911 | 46,8 | 50 | −60 562 | 16 767 | 0,81 | −0,078 | 63 058 | 0,53 | 0,61 | +27 028 |
| v03 | long | 2 | 2 | 2 903 | 31,4 | 33,3 | −52 501 | 16 721 | 0,87 | −0,080 | 56 453 | 0,84 | 0,80 | +19 059 |
| v05 | long | 1 | 3 | 1 336 | 44,5 | 50 | −42 535 | 7 695 | 0,74 | −0,117 | 46 104 | 0,54 | 0,64 | +27 145 |
| v07 | long | 2 | 3 | 1 331 | 29,7 | 33,3 | −48 262 | 7 667 | 0,77 | −0,126 | 52 778 | 0,83 | 0,81 | +32 928 |
| v09 | long | 1,5 | 3 | 1 332 | 34,7 | 40 | −57 147 | 7 672 | 0,71 | −0,144 | 61 205 | 0,69 | 0,75 | +41 803 |
| v02 | short | 1 | 2 | 2 778 | 45,1 | 50 | −63 931 | 16 001 | 0,79 | −0,112 | 66 473 | 0,52 | 0,63 | +31 929 |
| v04 | short | 2 | 2 | 2 770 | 29,7 | 33,3 | −77 435 | 15 955 | 0,80 | −0,132 | 80 349 | 0,82 | 0,81 | +45 525 |
| v06 | short | 1 | 3 | 1 271 | 47,4 | 50 | −19 736 | 7 321 | 0,87 | −0,066 | 19 897 | 0,56 | 0,62 | +5 094 |
| v08 | short | 2 | 3 | 1 270 | 30,2 | 33,3 | −40 500 | 7 315 | 0,80 | −0,117 | 43 409 | 0,88 | 0,80 | +25 870 |
| v10 | short | 1,5 | 3 | 1 270 | 38,2 | 40 | −21 000 | 7 315 | 0,88 | −0,065 | 24 634 | 0,74 | 0,72 | +6 370 |

\* InvNet = odhad obrácené varianty: −Net − 2 × Fees (hrubý P&L změní znaménko, komise zůstanou). Optimistický – obrácený stop leží tam,
kde byl limitní target, takže v reálu bude mít skluz. **Nutno ověřit reálným během s Invert=true.**

Závěr:
* **Všech 10 variant ztrátových**, long i short, všechny R. Win rate je u každé varianty 2–5 p. b. pod break-evenem → signál Grail na NQ
  500 tick v tomto období nemá hranu ve směru signálu. Krátký test (1,5 dne) byl šum.
* MFE ≈ MAE (cena jde v průměru stejně daleko pro i proti) a jen 0,2–0,3 % obchodů dojde na 2R, když je target 1R → trailing/větší target nepomůže.
* Kandidáti na inverzi (podle odhadu): v04 (short 2R s2), v09 (long 1,5R s3), v07 (long 2R s3), v02 (short 1R s2), v01/v05 (long 1R).
  v06 a v10 jsou blízko nuly i po inverzi → vyřadit.
* Další krok: reálný Playback běh inverzí (Invert=true) pro v01, v02, v04, v05, v07, v09 + kontrolní neinvertované v04/v09
  na stejném období; pak ES a RTY (předtím stáhnout jejich replay data stejným postupem).
