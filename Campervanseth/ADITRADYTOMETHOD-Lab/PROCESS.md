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

## 5. Market Replay test (tick data) — strategie hostované v Control Center
**Strategie NEpouštět z grafu.** 10 instancí zapnutých najednou na grafu shodilo NT8
(`ChartControl.OnChanged` → „Destination array was not long enough“, race v UI). Z Control Center běží stabilně.

1. Control Center → Strategies: běžící strategie vypnout jen se souhlasem. Playback101: Edit Account → Initial cash **10 000 000**
   (jinak marže zabije instance; projeví se po novém připojení Playbacku).
2. Connections: odpojit Live a Simulation (otevřené pozice zůstanou), připojit **Playback** → Continue.
   Ovladač Playback: Start/End (např. 04.11.–07.11.). **Přetočení na začátek = odpojit a znovu připojit Playback** (posuvník ani změna data nepřetočí).
3. Strategies → pravým → New Strategy → TOMGrailTester: Variant 1, Instrument `nq 12-26` (Enter), Type **Tick**, Value 500,
   Days to load 2, Account Playback101, Enabled **vypnuté** → OK.
4. Pravým na řádek → Copy Strategy, pak Paste Strategy ×N. U každé kopie Edit Strategy → Variant = 2…N.
   Varianty: liché = long, sudé = short (long a short se tak testují vždy zvlášť); tag se generuje sám (`v05-L-1R-s3-b0.1-m0.3`).
5. `tom/arch.ps1` (odloží starý journal). Pak zapínat Enabled **po jednom** (každé zapnutí vyhodí Order Confirmation → OK, ~5 s pauza).
6. Rychlost Max (šipka nahoru ~15×) → Play. 4 dny NQ při Max ≈ 2 min pro 10 instancí; 3 měsíce (15.09.–13.12.) ≈ 9 h
   (zpomaluje s počtem obchodů a otevřenými chybovými dialogy). Chybové dialogy NT (OCO reuse, stop na špatné straně trhu) přehrávání
   nezastaví; průběžně zavírat OK. Kontrola zkreslení: `tom/ex.ps1` (rozpad exitů — nesmí být „Reject flat“ ve větším počtu).
7. Po doběhnutí `tom/rep.ps1` (jen řádky mode=PLAYBACK) → `report.txt` / `report.csv`. Kontrola: Net z reportu = Realized v gridu Strategies.
   `tom/jq.ps1 -t v05 [-last]` ukáže řádky jedné varianty, `tom/gr.ps1` logy (řádky `TOMJournal realtime/terminated … rows=… open=…`).

### Replay data — doplnění mezer (před každým delším testem)
NT nahrává replay jen když běží; nahrané dny bývají částečné. Kontrola: Tools → Historical Data → Loaded → Market Replay → instrument
(sloupce Begin/End; plný den = 6:00 → 5:59:59 další den, v pátek do ~23:00). Doplnění:
1. Odpojit Playback, připojit **Simulation** (stačí; Live netřeba).
2. Tools → Settings → Market data → odškrtnout *Enable market recording for playback* → Enter (OK je mimo obrazovku CRD). Jinak stažení odmítne.
3. Tools → Historical Data → Get Market Replay data: Instrument (`NQ 12-26` + Enter), Date (dvojklik, Ctrl+A, `dd.mm.rrrr`, Tab) → Download.
   ~10–15 s na den; během stahování je formulář zašedlý a další zadání se ignoruje → na konci znovu zkontrolovat seznam dnů. Částečný den se přepíše.
4. Nahrávání zase zapnout, Simulation odpojit, Playback připojit.

### Journal — proč z vlastních exekucí
`SystemPerformance.AllTrades` je u strategií z Control Center na Playbacku **prázdné** (trades=0, přestože Realized ≠ 0) a `OnPositionUpdate`
s ním nepomůže. TOMGrailTester proto skládá obchod z `OnExecutionUpdate` (vstupní order „TOM“ → výstupy Stop loss / Profit target /
Exit on session close), uzavírá i při flat pozici a při přechodu do realtime záznam vynuluje. Obchody otevřené v historické části
a uzavřené v realtime se do journalu nepočítají (proto se u některých variant liší od Realized o 1 obchod).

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
