# Manuál: test cizího NT8 balíku (indikátor / strategie) od GitHubu po vyhodnocení

Postup ověřený na ADITRADYTOMETHOD (13. 12. 2026). Ovládání Omenu přes Chrome Remote Desktop popisuje skill `omen-nt8-crd-control`.

## 0. Pravidla
- Pracuje se na **Omenu (Jirka_omen)** přes Chrome Remote Desktop v Claude in Chrome. Desktop aplikace běží na jiném PC (desktop-s10go5p).
- Nic se nemaže, jen přesouvá do záloh. Hesla, 2FA a live/prop pozice řeší uživatel.
- Před Playbackem zkontrolovat, co běží (L2Azimuth/Nemesis, otevřené pozice). Vypnutí a odpojení jen se souhlasem.

## 1. Získání a fork
1. Fork zdrojového repa na `hrebik/<repo>` (GitHub → Fork v Chromu).
2. Stáhnout a rozbalit ZIP v pracovním prostoru, zjistit obsah: `Indicators/`, `Strategies/`, `AddOns/`, DLL, `Info.xml` (verze NT exportu).
3. Přečíst kód a zapsat si pro každou položku:
   - **typ**: strategie (umí obchodovat) vs. **jen indikátor** (nejčastější případ),
   - **exportované série** (`[XmlIgnore] public Series<double> …`, `AddPlot`): signál, skóre, stav,
   - jestli indikátor sám počítá **stop/target** (kde a jak),
   - parametry a jejich výchozí hodnoty.

## 2. Indikátor → testovatelná strategie (POVINNÉ, když balík nemá strategii)
Indikátor neobchoduje, takže je potřeba definovat vstup a výstup:

| Kritérium | Jak určit |
|---|---|
| **Vstup** | Z exportované série signálu (např. `GrailSignal != 0`). Pokud indikátor nic neexportuje, přepsat podmínku signálu z kódu do strategie, nebo přidat do kopie indikátoru veřejnou `Series`. Vstup na open další svíčky (Calculate.OnBarClose + market order). |
| **Směr** | Znaménko / typ signálu (buy/sell, long/short). **Long a short se backtestují vždy zvlášť** (samostatné instance strategie). |
| **Stop** | Když ho indikátor počítá, převzít přesně jeho výpočet (stejný ATR, buffer, minimální riziko). Jinak: swing high/low signální svíčky ± k×ATR, nebo pevný počet ticků. |
| **Target** | `TargetR × riziko`, přepočítané od **skutečného fillu** (aby R:R sedělo). Testovat aspoň 1R a 2R. |
| **Další výstupy** | Opačný signál (volitelně), max. počet barů v obchodě, konec session. |
| **Filtry** | Minimální skóre, časové okno, 1 pozice najednou, bez otáčení. |
| **Inverze** | Když vyjde jasně ztrátová: obrátit směr a prohodit stop/target (1:2 → 2:1). |

Šablona: `Strategies/TOMGrailTester.cs`. Wrapper zapisuje každý obchod do `Documents\NinjaTrader 8\TOMJournal\tom-journal.csv` (zapnout „Write TOM journal“, tag = název indikátoru).

## 3. Instalace na Omen
1. Soubory (originály + wrapper) commitnout do forku. Instalační `.ps1` dát na cestu jen malými písmeny (`tom/…`).
2. Na Omenu otevřít **nový** PowerShell a spustit:
   `cd \users\jiris\downloads; iwr raw.githubusercontent.com/hrebik/ninjatrader/<sha>/tom/<skript>.ps1 -outfile s.ps1 -usebasicparsing; powershell -ep bypass -file s.ps1`
3. Skript zkopíruje `.cs` do `Documents\NinjaTrader 8\bin\Custom\{Indicators,Strategies}` (existující soubory přesune do `.bak`).
   Balíky s DLL nebo `.zip` exportem se importují přes Tools → Import → NinjaScript Add-On.

## 4. Kompilace
1. New → NinjaScript Editor → otevřít wrapper → ikona Compile (zásobník se šipkou). **Ne F5**, ta jde do prohlížeče.
2. Chyby v cizích `@`-souborech = nesoulad verze NT (řeší `tom/fixat.ps1`). Chyby ve vlastním kódu opravit ve forku a nainstalovat znovu.
3. Ověřit čas `ninjatrader.custom.dll` (musí být čerstvý).

## 5. Market Replay test (tick graf)
1. Control Center → Strategies: běžící strategie vypnout jen se souhlasem.
2. Connections: odpojit Live a Simulation, připojit **Playback** → Continue.
3. New → Chart: instrument (`nq 12-26`, `es 12-26`, `rty 12-26`), **Tick**, hodnota (NQ 500 tick, ES/RTY podle rychlosti trhu 300–500), Days to load 5 → Enter.
4. Ovladač Playback: Start = nejstarší den replay dat (`db\replay\<instrument>`), End = poslední.
5. Graf → Indicators: originální indikátor (vizuální kontrola signálů) + **TOMJournal** (Runs = AllRuns).
6. Graf → Strategies: wrapper ×4 — **long a short vždy zvlášť**: Long 1R, Long 2R, Short 1R, Short 2R (Trade longs / Trade shorts, Journal tag `L1`, `L2`, `S1`, `S2`), Account Playback101, Enabled → OK. Před během `tom/arch.ps1` (odloží starý journal).
7. Rychlost Max → Play. Průběh hlídat v Control Center → Strategies (Realized) a v panelu TOMJournal.
8. Po doběhnutí: `tom/rep.ps1` → `TOMJournal\report.txt` / `report.csv` (instrument × směr × R). Pak další instrument.

## 6. Vyhodnocení
Pro každou kombinaci instrument × R:R:
- počet obchodů, win rate vs. **break-even** (1R: 50 %, 2R: 33,3 %), profit factor, net, expectancy v R, max DD, nejdelší série proher, průměrná délka obchodu,
- rozpad long/short a podle skóre signálu,
- verdikt: **edge / bez edge / jasně ztrátová → otestovat inverzi**,
- kontrola věrohodnosti: málo obchodů (< 30) = jen orientačně; ambivalentní svíčky (stop i target ve stejné svíčce) přes Order fill resolution High.

Výsledky zapsat do README (sekce Výsledky) a do projektu.

## 7. Úklid
- Playback odpojit, Live a Simulation připojit zpět. L2Azimuth zapnout jen na pokyn uživatele.
- Zavřít vlastní PowerShell a kartu CRD.
