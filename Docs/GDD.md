# Dokument Projektu Gry (GDD) – Szablon Projektowy
<span style="color:#c62828;">*Legenda kolorów: **Tekst czarny** = oryginalna treść dokumentu GDD (przetłumaczona na język polski) | **Tekst czerwony** = dodatki, mechaniki, systemy, drzewa zachowań oraz aktualizacje zaimplementowane lub zaproponowane przez AI.*</span>

## 1. Podsumowanie Gry (High Concept)
- **Tytuł roboczy:** Kuro and Shiro Strike Back Deluxe Definitive Diamont Edition!
- **Gatunek:** Platformówka kooperacyjna 2D z zagadkami logicznymi i elementami Metroidvanii.
- **Tryb gry:** Lokalny co-op dla dwóch graczy (opcja wspólnej klawiatury – WASD + Strzałki – lub obsługa kontrolerów<span style="color:#c62828;">: 1 klawiatura + 1 pad albo 2 pady, z przygotowaną furtką architektoniczną pod przyszły co-op po sieci LAN poprzez interfejs `ICoopNetworkTransport`</span>).
- **Główne inspiracje:**
  - *Fireboy and Watergirl* – asymetryczna współpraca przy zagadkach środowiskowych.
  - *Twin Shot* – mechanika łuku, wykorzystywanie strzał jako tymczasowych platform oraz walka w kooperacji.
  - *Celeste* – responsywny model poruszania się (game feel) i precyzyjne wyzwania platformowe.
  - *Hollow Knight* – struktura świata w stylu Metroidvanii, eksploracja oraz walki z bossami o unikalnych wzorcach zachowań.
  - <span style="color:#c62828;">*Noita* – diegetyczny sklep w świecie gry, w którym przedmioty stoją na fizycznych postumentach i kupuje się je bezpośrednią interakcją (`IInteractable`) zamiast przez menu ekranowe.</span>
- **Krótki opis:** Dwóch graczy przemierza połączony świat pełen zagadek logicznych, pułapek i przeciwników. Kluczem do postępu jest ścisła współpraca, wykorzystywanie mechaniki strzelania do manipulowania otoczeniem i tworzenia ścieżek oraz zdobywanie nowych umiejętności odblokowujących wcześniej niedostępne obszary.

## 2. Filary Projektowe (Design Pillars)
1. **Współpraca ponad indywidualizm:** Większość zagadek logicznych wymaga skoordynowanych działań obu graczy (np. jeden gracz tworzy platformę ze strzały lub blokuje rykoszet, gdy drugi aktywuje odległy mechanizm). Zagadki solo służą wyłącznie jako urozmaicenie tempa lub elementy samouczka.
2. **Instrumentalne użycie walki (strzały jako element otoczenia):** Pociski nie służą wyłącznie do eliminowania wrogów – są kluczowym elementem projektowania poziomów (wbijają się w ściany jako platformy, odbijają od wyznaczonych powierzchni i aktywują przełączniki).
3. **Satysfakcjonująca eksploracja (Metroidvania):** Świat nagradza ciekawość. Zboczenie z głównej ścieżki prowadzi do sekretów, monet lub opcjonalnych wyzwań. Zdobywanie nowych umiejętności otwiera skróty i nowe strefy.
4. **Wyzwanie i precyzja:** Responsywne sterowanie pozwala na płynne pokonywanie sekcji platformowych, podczas gdy starcia z bossami testują zarówno refleks, jak i umiejętność podziału ról między graczami.

## 3. Rdzeń Rozgrywki (Core Gameplay)
- **Główna pętla rozgrywki:**
  Eksploracja połączonych lokacji → Rozwiązywanie zagadek środowiskowych → Pokonywanie przeciwników → Zdobywanie zasobów lub nowych umiejętności → Odblokowanie dostępu do kolejnej strefy → Walka z bossem.
- **Cele gry:**
  - **Cel główny:** Przemierzenie świata gry, zdobycie wszystkich kluczowych umiejętności i pokonanie finałowego bossa.
  - **Cele poboczne:** Zbieranie monet, odkrywanie ukrytych pokoi oraz sekretów w geometrii poziomów.
- **Unikalne cechy gry (USP):**
  - Połączenie kooperacyjnych zagadek w stylu *Fireboy and Watergirl* ze strukturą progresji znaną z gier Metroidvania.
  - Wielofunkcyjna mechanika strzelania (tworzenie platform ze strzał, fizyka rykoszetów, aktywacja przełączników).
  - Pełna grywalność w kanapowym trybie co-op na jednej klawiaturze bez utraty komfortu sterowania.
- **Grupa docelowa i platforma:**
  - **Platforma:** PC (Steam / Itch.io).
  - **Odbiorcy:** Fani platformówek, kooperacyjnych gier logicznych i Metroidvanii szukający tytułu do lokalnego trybu wieloosobowego.

## 4. Mechaniki i Systemy

### 4.1. Istniejące mechaniki (zaimplementowane w prototypie)
- **Poruszanie się:** Podstawowy ruch i skakanie dla dwóch niezależnych postaci.
  - <span style="color:#c62828;">**Game Feel w stylu Celeste (`PlayerController`):** Coyote Time (`0.1s`), Jump Buffering (`0.1s`), Variable Jump Height (`jumpCutMultiplier` + `lowJumpGravityMultiplier`), dynamiczny łuk skoku dostrojony pod kamerę (`jumpHeight = 3.2`, `jumpSpeed = 14.5`, `fallGravityMultiplier = 1.65`), Podwójny Skok (`2.6u`), kierunkowy Dash (z kosztem staminy i limitem użyć w powietrzu), Wall Slide oraz Wall Jump (`(9.5, 13.5)`) z precyzyjnym badaniem normalnych powierzchni (`BoxCast`) i blokadą wielokrotnego odbijania się od tej samej ściany.</span>
  - <span style="color:#c62828;">**Animacje proceduralne, Mostek Animatora i Wizualny „Juice” (`PlayerJuiceVisuals`, `PlayerAnimatorBridge`, `GameParticlesUtility`, `HitstopManager`):** Pełny zestaw proceduralnych animacji 2D na obecnych sprite'ach (oddychanie w bezruchu, rytmiczny bieg z pochyleniem i kurzem spod łapek, foot-anchored Squash & Stretch bez zniekształcania kolidera, salto 360° przy Double Jumpie, pochylenie przy Wall Slide, **widoczny obracający się 360° łuk z naciąganą cięciwą i świecącym grotem HDR**, duchy/smugi po Dashu, błysk obrażeń i pochylenie w stanie Downed). Mostek **`PlayerAnimatorBridge`** automatycznie przełączy się na prawdziwe klipy `AnimatorController` (`Speed`, `VelocityY`, `AimCharge`, `IsGrounded`, `IsWallSliding`, `IsAiming`, `IsDashing`, `IsDowned`, `Jump`, `DoubleJump`, `Dash`, `Hurt`), gdy w przyszłości powstaną sprite-sheety. Całość uzupełniają cząsteczki pikselowe, Hitstop i Camera Shake.</span>
- **Strzelanie z łuku:**
  - Strzały wbijają się w wyznaczone powierzchnie i pozostają w nich, umożliwiając graczom wskakiwanie na nie. <span style="color:#c62828;">(Biała lista `ArrowStickySurface`: strzały wbijają się WYŁĄCZNIE w wyznaczone powierzchnie lepkie — oraz Ciężkie Strzały w `PressurePlate` — a od wszystkich pozostałych ścian odbijają się nieszkodliwie i znikają. Wbite strzały płynnie poruszają się razem z ruchomymi platformami.)</span>
  - Strzały odbijają się (rykoszetują) od dedykowanych powierzchni<span style="color:#c62828;">, obejmujących zarówno statyczne lustra `ArrowReflectiveSurface`, jak i obrotowe lustra `RotatableMirror` (odbicia widoczne są na żywo w kropkach podglądu trajektorii).</span>
  - Strzały mogą aktywować przełączniki (triggery) wymagające trafienia jednego gracza lub jednoczesnego/sekwencyjnego trafienia obu graczy.
  - <span style="color:#c62828;">**5 typów strzał (`PlayerArrowShooter`, `ArrowProjectile`):** Standardowa, Ciężka (wciska `PressurePlate`, odporna na wiatr), Z linką / Grapple (przyciąga strzelca z rysowaną liną), Przebijająca pancerz (szybsza, przebija ściany/wrogów) oraz Ognista (podpala bariery `FlammableObject` i zgaszone pochodnie `TorchLight2D`, świecąc jak flara). Pełne celowanie analogowe 360° na padach, kropki trajektorii zakrzywiane przez wiatr, opcjonalne zużycie staminy przy naciągu łuku oraz **ciągła detekcja promieniowa (swept raycast)** od środka gracza do punktu wystrzału i między klatkami fizyki, całkowicie blokująca możliwość przestrzelenia cienkich ścian (w tym `StickyWall`) z bliskiej odległości oraz tunelowania szybkich strzał.</span>
- **Interakcje środowiskowe:** Działające przesuwne drzwi i ruchome platformy.
  - <span style="color:#c62828;">**Kruche ściany (`BreakableWall`):** Solidne bariery niszczone przez Dash gracza (opcjonalnie w Inspektorze również Ciężką/Przebijającą strzałą), służące do ukrywania sekretów i skrótów Metroidvanii.</span>
  - <span style="color:#c62828;">**Obrotowe lustra (`RotatableMirror`):** Płynny obrót o `45°` (lub własne kąty) przez `IInteractable` albo `ITriggerable`.</span>
  - <span style="color:#c62828;">**Modularne strefy wiatru i generatory (`WindZone2D`, `WindGenerator`):** Kierunkowe podmuchy spychające graczy (Dash przebija wiatr) i zakrzywiające lot strzał oraz podgląd trajektorii. Generatory obsługują tryby `AlwaysOn`, `TriggerOnly` oraz cykliczny `Pulsed` (`Idle → Telegraph → Blow`) z gotowym API `TriggerSingleGust()` pod przyszłego przeciwnika wiatrowego.</span>
  - <span style="color:#c62828;">**Bloki i bariery przypisane do kotów (`PlayerPhaseBlock`):** Platformy wyłącznie dla Kuro lub Shiro (`PlatformForTarget`) oraz bariery przepuszczające tylko jednego kota (`PassThroughForTarget` / `BlockTargetOnly`), z opcją zamiany koloru przez `ITriggerable`.</span>
  - <span style="color:#c62828;">**Trampoliny / Jump Boost (`JumpPad`):** Sprężynowe wyrzutnie (pionowe lub skośne) wybijające graczy wysoko, resetujące zdolności powietrzne i blokadę Wall Jumpa, sterowalne przez `ITriggerable`.</span>
  - <span style="color:#c62828;">**Platformy jednostronne (`OneWayPlatform`):** Automatycznie skonfigurowane `PlatformEffector2D` pozwalające wskakiwać od dołu bez uderzania głową, opcjonalnie zeskakiwać w dół (`S` / `Strzałka w dół` / gałka w dół) oraz strzelać łukiem w górę przez spód platformy.</span>
  - <span style="color:#c62828;">**Interaktywne dźwignie (`InteractableSwitch`), płyty naciskowe (`PressurePlate`), łatwopalne bariery (`FlammableObject`), tarcze z blokadą trajektorii/rykoszetu (`ArrowToggleTrigger` z `requireTrajectoryAim` i `requireRicochetBounce` uniemożliwiającymi strzały na ślepo lub omijanie zagadek z lustrem) oraz bezpieczne kooperacyjne kapliczki (`AbilityShrine` z zasięgiem wykrywania obu graczy `requireBothPlayersNearby`, chroniącym przed zamknięciem partnera za drzwiami).**</span>
- **Ekonomia / Znajdźki:** System zbierania monet <span style="color:#c62828;">(`CoinPickup` / `WispCoin` z opcjonalnym filtrem tylko dla P1 lub P2, aktywacją triggerem, limitem czasu `workingTime`, metodami wydawania `TrySpendCoins` oraz fizycznym dropem mniejszych, animowanych Wispów z pokonanych wrogów: 1 Wisp z `PatrolEnemy` / `FlyingEnemy`, 2 z `ShieldedEnemy` oraz fontanna 10 Wispów z Bossa `TwinPhaseBoss`).</span>
- <span style="color:#c62828;">**Diegetyczny Sklep w świecie gry (styl *Noita* — `ShopPedestal`):** 4 fizyczne postumenty ze świecącymi reliktami HDR, światłem 2D i tabliczkami cen ustawione we wnęce w Hubie (`X = 4.0..8.8`), bez żadnego okna sklepu. Oferują wspólne ulepszenia dla Kuro i Shiro: **+25 Max HP** (5 monet), **+40% Regeneracji Staminy i -20% czasu naciągu łuku** (6 monet), **+25% Obrażeń Strzał** (7 monet) oraz **+1 Limit Aktywnych Strzał** (8 monet). Zakup działa natychmiast przyciskiem Interakcji (z ulepszonym wyborem najbliższego obiektu i priorytetem Revive), uruchamia cząsteczki, dźwięk i baner oraz zapisuje się na stałe w JSON.</span>
- <span style="color:#c62828;">**System Zapisu i Wczytywania JSON (3 Sloty w stylu *Hollow Knight* — `SaveGameManager`, `SaveSlotData`):** 3 niezależne sloty w `MainMenuController` z podglądem `%` ukończenia, czasu gry, monet, odkrytych pokojów, liczby śmierci, odblokowanych mocy oraz oknem potwierdzenia usunięcia slotu. Auto-zapis atomowy (`.tmp → .json`) w `Application.persistentDataPath/Saves/slot_1..3.json` na Checkpointach, Kapliczkach, po pokonaniu Bossa, odkryciu pokoju, zakupie w Sklepie i powrocie do Menu (+ ręczny przycisk „Save Game” w Menu Pauzy i dyskretna ikonka „Zapisywanie...”). Zapisuje 100% trwałego stanu świata (umiejętności, strzały, monety, Fog of War, drzwi z ochroną bram niepokonanych bossów, kapliczki, pochodnie, lustra, dźwignie, tarcze, ściany, bariery, sklep) oraz **zarówno ID, jak i zapasowe koordynaty aktywnego Checkpointu** (odporne na zmiany hierarchii podczas Level Designu), odradzając zwykłych przeciwników i natychmiast przeskakując kamerą (`CoopSplitScreenCamera.SnapToPlayersImmediate()`) do bezpiecznie ustawionych kotów z pełnym HP. Na świeżo załadowanej scenie aplikuje zapis w miejscu bez nadpisywania niezapisanych zmian w Edytorze Unity, a przy pominiętym Menu Głównym uruchamia bezpieczną sesję bez nadpisywania slotów.</span>
- <span style="color:#c62828;">**System Powiadomień Banerowych (`GameBannerUI`):** Kolejkowane, płynnie animowane banery w górnej części ekranu przy odblokowaniu umiejętności, zakupie w sklepie, odkryciu nowego pokoju, pokonaniu bossa i wczytaniu slotu, oraz dyskretna pulsująca ikonka zapisu w prawym dolnym rogu.</span>
- <span style="color:#c62828;">**Kooperacyjny system Wskrzeszania (Revive), Relokacji i Checkpointów (`PlayerVitals`, `Checkpoint`, `HazardZone`, `HealthPickup`):** Każdy gracz posiada **1 ładunek wskrzeszenia** między Checkpointami (`maxRevivesPerCheckpoint = 1`, widoczny na `CoopHUD`). Utrata całego HP przy żywym partnerze i dostępnym ładunku wprowadza kota w 10-sekundowy stan **Powalenia (Downed)** i **automatycznie przenosi go na najbliższe bezpieczne pole na podłożu (z dala od kolców, pułapek i ścian)**, aby partner mógł go bezpiecznie wskrzesić z 50% HP (`E`/`Enter`/`Y`, zużywa ładunek). Ponowna utrata HP bez ładunku wskrzeszenia, upływ czasu, powalenie obu kotów lub strefa `instantKill` resetuje **obu graczy** do aktywnego Checkpointu. **Checkpoint odnawia zarówno pełne HP, jak i ładunki wskrzeszeń.** Ponadto na poziomach można stawiać obiekty lecznicze **`HealthPickup`** z konfigurowalną zmienną `healAmount` (w Inspektorze), opcją leczenia obu kotów naraz oraz ochroną przed zmarnowaniem przy pełnym HP.</span>
- <span style="color:#c62828;">**Dynamiczna Kamera Kooperacyjna (`CoopSplitScreenCamera`, `DynamicSplitScreen.shader`, `CameraLockZone`):** Kadr zbalansowany między *Celeste* a *Hollow Knight* (`minOrthoSize = 6.8`, `maxOrthoSize = 9.5`, `splitOrthoSize = 6.8`, `zoomPadding = 3.5`), z wyprzedzeniem kadru przy celowaniu i biegu (`aimLookAheadDistance = 1.6`, `moveLookAheadX = 0.75`), wygładzaniem niezależnym od FPS, **bezszwowym przejściem Split-Screen bez przeskoku (`_splitBlend`)** (kamery pomocnicze startują z dokładnej pozycji/zoomu kamery głównej i płynnie rozsuwają się/zsuwają z zanikającą linią podziału), strefami blokady pokoju/bossa oraz wstrząsami ekranu.</span>
- <span style="color:#c62828;">**Zaimplementowani Przeciwnicy z aktywnym AI i respawnem (*Hollow Knight*):** `PatrolEnemy` (wykrywanie, pościg z blokadą krawędzi, telegrafowany doskok), `FlyingEnemy` (2 tryby ataku: pikowanie `DiveSwoop` oraz strzał kulą `RangedProjectile`), `ShieldedEnemy` (kierunkowa tarcza z przodu, szarża z podrzuceniem) oraz Boss **`TwinPhaseBoss` (*Chimera Zmierzchu*)**. Szczegółowe opisy i pełne **Drzewa Zachowania (Behavior Trees)** znajdują się w Sekcji 10. Zwykli wrogowie odradzają się przy resecie na Checkpoincie (`Checkpoint.OnAllPlayersRespawnedAtCheckpoint`), podczas gdy kapliczki, zebrane monety, otwarte skróty i pokonany boss pozostają trwale zapisane.</span>
- <span style="color:#c62828;">**Narzędzie Testowe Solo Dev (`SoloDevTester`):** Włączane klawiszem `F1` lub z Menu Pauzy (domyślnie wyłączone w buildach Release). Umożliwia jednej osobie wygodne testowanie mechanik co-op: `Tab` przełącza kontrolę między Kuro i Shiro na jednym zestawie WASD/Pad, `F2` włącza automatyczne podążanie partnera AI, `F3` teleportuje partnera obok, `F4` łączy oba koty, `F5` przenosi przed arenę bossa, `F6` włącza God Mode, `F7` testuje Revive, a `F8` odblokowuje wszystkie umiejętności i strzały.</span>
- <span style="color:#c62828;">**System Audio (`AudioManager`):** Centralna pula 12 kanałów SFX (z losową modulacją wysokości pitch), płynne przejście muzyki eksploracja ↔ boss (crossfade), zapisywane poziomy głośności Master/SFX/Music, sloty na własne pliki `AudioClip` oraz proceduralna synteza retro-fallback dla wszystkich 30 zdarzeń gry (w tym `ShopBuy`, `ShopDenied`, `CoinDrop`, `SaveComplete` i `HealPickup`).</span>
- <span style="color:#c62828;">**Menu Główne, Wybór Sterowania, 3 Sloty Zapisu oraz Steam Remote Play Together / Netcode (`MainMenuController`, `CoopSessionConfig`, `CoopNetArchitecture`):** Wybór trybu **Steam Remote Play Together (Auto Hot-Plug)**, Dzielona Klawiatura, Klawiatura + Pad (z zamianą ról P1/P2) lub Dwa Pady, ekran wyboru 3 slotów zapisu JSON z podglądem postępu i potwierdzeniem usunięcia, suwaki audio oraz dedykowany panel **Steam Remote Play & Online Netcode** (uruchamianie Remote Play Together, zaproszenie znajomego przez nakładkę Steam, Host Steam Lobby i Host/Join LAN).</span>
- <span style="color:#c62828;">**Architektura Sieciowa pod Steam Remote Play Together i Steam Netcode (`CoopNet`, `CoopNetBootstrap`, `ISteamCoopBridge`, `INetSyncable`, `CoopPlayerInputFrame`):** Cała gra jest przygotowana pod bezszwowe działanie w **Steam Remote Play Together** (`Application.runInBackground = true`, automatyczne wykrywanie Hot-Plug podłączanych/odłączanych padów gości przez `InputSystem.onDeviceChange` z powiadomieniem banerowym, czyszczenie wciśniętych stanów przy otwarciu nakładki Steam `Shift+Tab`) oraz pod przyszły pełny **Steam Online Netcode** (Steamworks.NET / Facepunch + Unity NGO / SteamNetworkingSockets): wszystkie kluczowe mutacje stanu świata (`SaveGameManager`, `Checkpoint`, `AbilityShrine`, `ShopPedestal`, `TwinPhaseBoss`, `CoinPickup`, `BreakableWall`) są chronione strażnikiem autorytetu `CoopNet.IsAuthoritative` i emitują zdarzenia `CoopNet.BroadcastEvent(...)`, a `PlayerController` i `PlayerArrowShooter` wspierają własność lokalną (`CoopNet.IsLocalPlayer`) oraz odbieranie serializowanych ramek wejścia `CoopPlayerInputFrame` od zdalnego klienta.</span>
- <span style="color:#c62828;">**Spójna Typografia Gry – Cormorant Unicase (`GameFontTheme`, `GameFontUtility`):** Centralny motyw czcionek (`Assets/Resources/GameFontTheme.asset`) podpinający wszystkie 5 wag czcionki `CormorantUnicase` (Regular, Medium, SemiBold, Bold, Light) do każdego ekranu UI (Menu, Sloty, HUD, Pauza, Mapa, Banery, Pasek Bossa, SoloDevHUD, Podpowiedzi Interakcji) oraz wszystkich napisów w świecie gry (`ShopPedestal`, `WorldObjectLabel`, wskaźniki wrogów — z bezpieczną podmianą materiału atlasu w `TextMesh`).</span>
- <span style="color:#c62828;">**System Lokalizacji Wielojęzycznej PL / EN / DE + Furtka pod Przyszłe Języki (`LocalizationManager`, `L`):** Pełne tłumaczenie interfejsu, Menu Głównego, slotów zapisu, Menu Pauzy, HUD-u, Mapy Świata, paska Bossa, Sklepu Noita, banerów powiadomień, opisów sterowania Steam Remote Play, podpowiedzi interakcji oraz automatycznych etykiet `WorldObjectLabel` w 3 językach (**Polski, English, Deutsch**) z przełącznikiem na żywo w Menu Głównym i Menu Pauzy (bez przeładowywania sceny, zapisywane lokalnie w `PlayerPrefs`). Posiada otwartą furtkę pod przyszłe języki (automatyczne wczytywanie słowników JSON z `Resources/Localization/{code}.json` oraz `StreamingAssets/Localization/{code}.json` lub przez `LocalizationManager.RegisterCustomLanguage()`).</span>
- <span style="color:#c62828;">**Mapa Świata Metroidvanii z Fog of War i Licznikiem Postępu (`WorldMapUI`, `MapRoomZone`):** Otwierana klawiszem `M`, przyciskiem `Select/Back` na padzie lub z Menu Pauzy. Bez tekstowych nazw pokojów — rozróżnia obszary wyłącznie kolorami granic i wypełnień (szkarłatna ramka Areny Bossa, turkusowy Hub, złote Sekrety, zielony Biom 1, szmaragdowa Brama Biomu 2), ikonami (Checkpoint, Kapliczka, Sklep, Boss), kropkami pozycji P1/P2 oraz górnym paskiem postępu (`% ukończenia`, odkryte pokoje, monety, czas gry, śmierci i numer slotu). Posiada Mgłę Wojny (Fog of War) i slot `customMapBackground` pod przyszłą ręcznie malowaną mapę.</span>
- <span style="color:#c62828;">**Dynamiczny System Światła, Cieni i Atmosfery 2D (URP 2D — `PlayerLightAura`, `LightingZone2D`, `DarknessMaskZone2D`, `TorchLight2D`, `ShadowCaster2D`, `AtmospherePostProcessController`):** Pełna oprawa świetlna budująca klimat i obsługująca prawdziwe ciemne jaskinie — także na dzielonym ekranie (Split-Screen):</span>
  - <span style="color:#c62828;">**Lokalna Maska Ciemności z płynnymi krawędziami (`SoftDarknessMask2D.shader`, `DarknessMaskZone2D`):** Przyciemnia wyłącznie wybrane lokacje w przestrzeni świata (niezależnie od sąsiednich jasnych pokojów!) z miękkim gradientem na wejściach (`edgeSoftness` w jednostkach świata) oraz dynamicznym wycinaniem kręgów światła przez wszystkie aktywne `Point Light 2D` (koty, pochodnie, strzały, checkpointy, kapliczki, monety, boss).</span>
  - <span style="color:#c62828;">**Maska Izolacji Granic Mapy z aktualizacją na bieżąco (`WorldBoundsDarknessMask2D.shader`, `WorldBoundsDarknessMask2D`):** Dedykowana, nieprzenikniona maska ciemności (`Alpha = 1.0`, nieprzebijana przez światła) z **3 trybami aktualizacji na żywo (`MaskSourceMode`)**: domyślnym `Combined_TilemapAndRooms` (automatycznie wykrywa wycięte wnętrza pokoi prosto z `GroundTilemap` przez flood-fill z automatycznym domknięciem morfologicznym wyłomów do 6 kafelków + dwuprzebiegowe pole odległości SDF w teksturze `R8` i łączy je z `MapRoomZone`), `TilemapOnly` (100% sterowana samym kształtem kafelków, reaguje też na zasypywanie pokoi) oraz `MapRoomZonesOnly`. Reaguje w czasie rzeczywistym na malowanie/wycieranie `RuleTile` (`Tilemap.tilemapTileChanged`), przesuwanie/skalowanie `MapRoomZone` w Scene View (`EditorApplication.update`, `Undo/Redo`), automatycznie odświeża materiał i stan po powrocie z Play Mode (`playModeStateChanged`) oraz posiada przełącznik `Hide In Scene View`. Całkowicie odcina widoczność pustki poza granicami gry — na wspólnym ekranie i w Split-Screenie.</span>
  - <span style="color:#c62828;">**Subtelna Dynamiczna Widoczność Linii Wzroku (`DynamicVisibility2D.shader`, `DynamicVisibility2D`):** System kooperacyjnego pola widzenia 360° (256 promieni na każdego z graczy z płynną interpolacją i 5-punktowym miękkim półcieniem penumbra). Obszary zasłonięte solidnymi ścianami (np. sąsiedni pokój za murem lub zamkniętymi drzwiami), których nie widzi żaden z kotów, są subtelnie przyciemnione (`occlusionColor`), podczas gdy widok z linii wzroku Kuro i Shiro sumuje się (`max(visP1, visP2)`), a widziana grubość frontowych ścian pozostaje jasna (`wallPeekMargin`).</span>
  - <span style="color:#c62828;">**Aury kotów, pochodnie, cienie 2D i czytelne efekty VFX w ciemnościach:** Oba koty posiadają równe aury `PlayerLightAura` (błękitna dla Kuro, złota dla Shiro) sterowane przez ON/OFF w Inspektorze oraz automatycznie per kot przez `LightingZone2D`. Ściany (`GroundTilemap` z `ShadowCaster2D` jawnie podpiętym pod `CompositeCollider2D` przez `ShadowShape2DProvider_Collider2D` na wszystkich Sorting Layers) oraz drzwi/bariery rzucają realne cienie 2D. Wszystkie pociski i ataki są w 100% widoczne w mroku (renderowane w Unlit HDR ponad Maską Ciemności + URP Bloom): strzały mają świecące smugi `TrailRenderer` i światło (`FireArrow` jak pochodnia), kule energii `BossProjectile` mają biały rozżarzony rdzeń + smugę + światło, kolce `GroundSpikeHazard` mają świecącą szczelinę + pionowy promień telegrafu + światło, `TwinPhaseBoss` emituje falę uderzeniową HDR przy zmianie polarności, a `FlyingEnemy` rysuje świecącą linię telegrafu pikowania.</span>
  - <span style="color:#c62828;">**Shadery atmosferyczne, Post-Processing URP i niezależne oświetlenie kamer w Split-Screenie:** Ukośne promienie światła słonecznego/księżycowego (`SunbeamGodRays2D.shader`), płynąca proceduralna mgła przy ziemi (`ScrollingMist2D.shader`), unoszące się pyłki/świetliki/zarodniki/żar (`AmbientAtmosphere2D`), 5-warstwowa paralaksa tła (`ParallaxBackground2D`) oraz globalny URP **HDR Bloom** + dynamiczna kinowa **Winieta** (`AtmospherePostProcessController` działający na RenderTextures HDR w Split-Screenie). Podczas Split-Screenu `LightingZone2D` utrzymuje osobne, płynnie interpolowane stany oświetlenia i winiety dla Gracza 1 i Gracza 2 (`_p1State`, `_p2State`), przełączane per kamera w `RenderPipelineManager.beginCameraRendering` (z płynnym przejściem `SmoothSplitBlend`) — dzięki czemu wejście jednego gracza do ciemnej lokacji nie przyciemnia obrazu drugiego gracza przebywającego na jasnym obszarze.</span>

### 4.2. Planowane systemy (wymagające implementacji)

**System Kamery (Dynamiczna Kamera Co-op / Split-Screen)** <span style="color:#c62828;">*(Status: Zaimplementowano w Sekcji 4.1)*</span>
- **Cel:** Zapewnienie stałej widoczności obu graczy i kluczowych elementów zagadek bez ograniczania swobody eksploracji.
- **Założenia projektowe:**
  - **Tryb domyślny (Wspólny ekran):** Kamera płynnie śledzi punkt środkowy między dwoma graczami, dynamicznie dopasowując poziom oddalenia (zoom) do dystansu dzielącego postacie.
  - **Tryb podzielony (Dynamic Split-Screen):** Gdy gracze oddalą się poza ustalony próg (maksymalne oddalenie kamery), ekran płynnie dzieli się na dwa niezależne widoki (np. linia podziału dostosowująca się do kąta między graczami lub klasyczny podział pionowy/poziomy).
  - **Wyjątki:** Podczas walk z bossami i wewnątrz zamkniętych pokojów z zagadkami kamera może zablokować się na stałym kadrze obejmującym całą arenę.

**Przeciwnicy i Bossowie** <span style="color:#c62828;">*(Podstawowe i ulepszone archetypy + pierwszy Boss zaimplementowani; szczegółowe drzewa zachowania w Sekcji 10)*</span>
- **Zwykli przeciwnicy:**
  - **Archetypy podstawowe:**
    - Standardowy przeciwnik patrolujący między wyznaczonymi punktami. <span style="color:#c62828;">*(Zaimplementowano: `PatrolEnemy` z pościgiem i telegrafowanym doskokiem)*</span>
    - Latający przeciwnik patrolujący między wyznaczonymi punktami z ignorowaniem platform. <span style="color:#c62828;">*(Zaimplementowano: `FlyingEnemy` z trybami `DiveSwoop` i `RangedProjectile`)*</span>
  - **Przeciwnicy zaawansowani:**
    - Przeciwnik opancerzony z jednej strony; można go atakować od tyłu. Zwraca się ku pierwszemu zauważonemu graczowi i rusza w jego stronę. W spoczynku patroluje między wyznaczonymi punktami. <span style="color:#c62828;">*(Zaimplementowano: `ShieldedEnemy`)*</span>
    - <span style="color:#c62828;">*Planowany nowy wróg — Duch Wiatru (`WindSpiritEnemy`):* Wykorzystuje komponent `WindGenerator` + `WindZone2D` do telegrafowania i wystrzeliwania kierunkowych podmuchów zakłócających skoki i zakrzywiających strzały.</span>
- **Bossowie:**
  - Unikalne starcia wieńczące kluczowe sekcje mapy.
  - Każdy boss posiada indywidualny zestaw ataków (wzorców) oraz mechanikę wymagającą współpracy (np. ogłuszenie bossa wymaga jednoczesnego trafienia dwóch czułych punktów albo użycia strzał jako platform, by dosięgnąć czułego punktu u góry areny).
  - <span style="color:#c62828;">**Pierwszy Boss (zaimplementowany):** *Chimera Zmierzchu (`TwinPhaseBoss`)* — tarcza polarności Kuro/Shiro, kolce z ziemi z diegetycznym telegrafem, Faza 2 poniżej 50% HP z falami kolców i kulami energii (szczegóły w Sekcji 10.4).</span>
  - <span style="color:#c62828;">**Planowani Bossowie (Biomy 2–4):** (1) *Strażnik Lustrzanej Egidy* (rykoszety z obrotowych luster), (2) *Matriarchini Sów Wichru* (podmuchy wiatru + podwójne totemy), (3) *Strażnik Kuźni* (płyty naciskowe pod Ciężką Strzałę + tarcza rozbijana Dashem).</span>

**System Progresji i Odblokowywania Umiejętności (Metroidvania)** <span style="color:#c62828;">*(Kapliczki, umiejętności, Mapa z Fog of War, Sklep Noita i 3-slotowy Zapis JSON w pełni zaimplementowane w Sekcji 4.1)*</span>
- **Cel:** Przyznawanie dostępu do wcześniej zablokowanych obszarów (gatekeeping) oraz pogłębianie możliwości rozwiązywania zagadek i walki.
- **Sposób odblokowania:** Pokonanie bossa lub odkrycie specjalnej kapliczki/artefaktu w świecie gry.
- **Umiejętności:**
  - **Dash:** Pozwala graczom przeskakiwać szerokie przepaście lub unikać ataków bossów <span style="color:#c62828;">oraz rozbijać kruche ściany (`BreakableWall`)</span>.
  - **Double Jump i Wall Jump:** Zwiększają potencjał pionowej eksploracji w połączeniu ze strzałami.
  - **Modyfikacje strzał:** Np. ciężka strzała (wciska płyty naciskowe), strzała z linką/hakiem, strzała przebijająca pancerz, strzała ognista.
- <span style="color:#c62828;">**Sklep w świecie gry (styl *Noita* — zaimplementowany):** 4 diegetyczne postumenty `ShopPedestal` we wnęce Huba (+25 Max HP, +40% Stamina & Łuk, +25% Obrażeń Strzał, +1 Limit Strzał) z bezpośrednim zakupem w świecie gry za wspólne `WispCoiny` i trwałym zapisem w JSON.</span>
- <span style="color:#c62828;">**System Zapisu i Wczytywania (Save/Load JSON — zaimplementowany):** 3 niezależne sloty zapisu w `Application.persistentDataPath/Saves/slot_1..3.json` z auto-zapisem, pełną trwałością obiektów świata, respawnem zwykłych wrogów i bezpiecznym startem na ostatnim Checkpoincie.</span>
- <span style="color:#c62828;">**Steam Remote Play Together i Online Netcode (architektura gotowa):** Tryb **Steam Remote Play Together (Auto Hot-Plug + `runInBackground` + ochrona nakładki Steam)** działa od razu; pełny **Steam Online Co-op / LAN** wymaga już wyłącznie podpięcia adaptera `Steamworks.NET` / `Unity Netcode for GameObjects` pod gotowe interfejsy `CoopNet.SteamBridge` (`ISteamCoopBridge`) i `CoopSessionConfig.RegisteredNetworkTransport` (`ICoopNetworkTransport`).</span>

## 5. Sterowanie (Tabela Schematu Sterowania)
Projekt zakłada pełne wsparcie dla dwóch graczy grających jednocześnie na jednej klawiaturze (dzielona klawiatura) oraz alternatywną obsługę kontrolerów<span style="color:#c62828;"> (wybieraną w Menu Głównym: Dzielona Klawiatura, Klawiatura + 1 Pad z zamianą ról P1/P2 albo 2 Pady)</span>.

| Akcja | Gracz 1 (Klawiatura – Lewa strona) | Gracz 2 (Klawiatura – Prawa strona) | <span style="color:#c62828;">Kontroler (Xbox / PlayStation)</span> |
|---|---|---|---|
| **Ruch (Lewo / Prawo)** | A / D | Strzałka w lewo / Strzałka w prawo | <span style="color:#c62828;">Lewa gałka / Krzyżak (D-Pad)</span> |
| **Skok** | W | Strzałka w górę | <span style="color:#c62828;">A / Krzyżyk</span> |
| **Celowanie** | W / S / A / D (podczas celowania) | Strzałki (podczas celowania) | <span style="color:#c62828;">Prawa gałka (priorytet 360°) lub Lewa gałka / D-Pad</span> |
| **Strzał z łuku** | Spacja | Prawy Shift | <span style="color:#c62828;">RT (R2) lub X / Kwadrat</span> |
| **Umiejętność specjalna (Dash)** | Lewy Shift | Prawy Ctrl | <span style="color:#c62828;">B / Kółko lub LT (L2)</span> |
| **Pauza** | ESC (Pauza) | ESC (Pauza) | <span style="color:#c62828;">Start / Options (B / Kółko wznawia)</span> |
| **Interakcja** | E | Enter | <span style="color:#c62828;">Y / Trójkąt (także Wskrzeszanie i zmiana strzały)</span> |
| <span style="color:#c62828;">**Szybka zmiana strzały**</span> | <span style="color:#c62828;">E (z dala od obiektów)</span> | <span style="color:#c62828;">Enter (z dala od obiektów)</span> | <span style="color:#c62828;">LB (L1) / RB (R1)</span> |
| <span style="color:#c62828;">**Mapa Świata**</span> | <span style="color:#c62828;">M</span> | <span style="color:#c62828;">M</span> | <span style="color:#c62828;">Select / Back (View)</span> |
| <span style="color:#c62828;">**Dopiski prototypowe ON/OFF**</span> | <span style="color:#c62828;">F9</span> | <span style="color:#c62828;">F9</span> | <span style="color:#c62828;">Menu Pauzy → Object Labels</span> |

## 6. Świat Gry i Projektowanie Poziomów
- **Struktura świata:** Połączona mapa w stylu Metroidvanii podzielona na tematyczne biomy/strefy. Brak tradycyjnego podziału na oddzielne, rozłączne poziomy – gracze płynnie przechodzą między obszarami, odblokowując skróty.
- **Filozofia projektowania poziomów:**
  - **Zagadki logiczne:** Projektowane wokół symetrii i asymetrii ról. Przełączniki aktywowane strzałami, platformy wymagające podbicia ze strzały partnera oraz ściany rykoszetowe pozwalające omijać przeszkody<span style="color:#c62828;">, rozbudowane o bloki fazowe Kuro/Shiro, obrotowe lustra, generatory wiatru, trampoliny, dźwignie oraz ściany niszczone Dashem</span>.
  - **Satysfakcjonująca eksploracja:** Ukryte przejścia i opcjonalne sekcje platformowe zawierające monety lub skróty.
  - **Czytelność wizualna:** Ściany, w które mogą wbijać się strzały, powierzchnie odbijające (rykoszetowe) oraz powierzchnie neutralne muszą być wyraźnie rozróżnialne wizualnie (kolorem, teksturą lub obrysem).
    - <span style="color:#c62828;">*Klucz kolorystyczny w prototypie:* Sticky Surface = ciepły brąz drewna/korka; Neutral Surface = ciemny chłodny łupek; Lustro / Obrotowe Lustro = jasny cyjan; Bariera Palna = spalony pomarańcz; Krucha Ściana = spękany kamień; Platforma/Bariera Kuro = grafit / półprzezroczysty błękit; Platforma/Bariera Shiro = kość słoniowa / półprzezroczyste złoto; Trampolina = limonkowa zieleń; Strefa Wiatru = błękit + smugi wiatru (bursztynowy telegraf).</span>
- *[Do uzupełnienia: podział na strefy/biomy, opis wizualny otoczenia, rozmieszczenie punktów zapisu (checkpointów)].*
  - <span style="color:#c62828;">**Zaimplementowany Vertical Slice Biomu 1 — *Zielony Dziedziniec (Sunlit Courtyard)* (`Assets/Scenes/WorldMap.unity`):** Pojedyncza, ciągła scena Metroidvanii przygotowana pod bezszwową rozbudowę wszystkich przyszłych biomów (`SampleScene.unity` zachowano jako poligon testowy). Zbudowana na Unity `Grid` + `Tilemap` + `CompositeCollider2D` (zestaw kafelków 32×32 `Assets/Tiles/Biome1/`) z tłem `Normal BG`, cieniami `ShadowCaster2D`, 6 strefami oświetlenia `LightingZone2D` i 14 pochodniami `Torch2D`.</span>
    - <span style="color:#c62828;">**10-pokojowa pętla w stylu Hollow Knight (bez Dasha w Biomie 1):** Kuro i Shiro startują wyłącznie ze **zwykłym skokiem i standardową strzałą**. (1) **Courtyard Hub** (`Checkpoint_Hub`, trening `OneWayPlatform` + `StickySurface`, pusta wnęka pod przyszły sklep *Noita*, wysoki szyb w suficie na Double Jump) → (2) **Galeria Luster i Strzał** (ściana osłonowa + `RotatableMirror` + `ArrowToggleTrigger` z wymogiem odbicia i trajektorii, `PatrolEnemy`, `DualPlayerArrowTrigger`) → (2B) **Przeprawa Dziedzińca** (kolce, bonusowe monety P1/P2, `PatrolEnemy`) → (3) **Komnata Kapliczki Wall Jumpa** (z `Checkpoint_Shrine` chroniącym przed softlockiem oraz `WallJumpShrine` z zasięgiem obu graczy `bothPlayersRange = 8.5` — aktywacja odblokowuje **Wall Jump**, **zamyka drzwi powrotne `ShrineDoor_Back`** i **otwiera `ShrineDoor_Forward`**, zostawiając jedyną drogę naprzód do bossa!) → (4) **Szyb Wspinaczkowy** (komin na naprzemienny Wall Jump) + (4B) **Ciemna Ukryta Jaskinia Monet** (`ambient = 0.08`, zgaszona pochodnia do rozpalenia, 6 monet `WispCoin`) → (5) **Komnata Podziału** (`Checkpoint_Split`, `JumpPad`, ścieżki fazowe Kuro/Shiro, dźwignia, `FlyingEnemy`) → (6) **Przedsionek Bossa** (`ShieldedEnemy`, przepaść `KillZone` z podmuchem `WindGenerator`, `BossArena_Checkpoint`) → (7) **Arena Bossa (*Chimera Zmierzchu*)** (zwycięstwo aktywuje **Kapliczkę Double Jumpa**, otwiera skrót `BossReturnShortcutDoor` prosto do Hubu i ponownie otwiera `ShrineDoor_Back`) → (9) **Górne Podejście** (wspinaczka nad Hubem z użyciem Double Jumpa i Wall Jumpa do zapieczętowanej **Bramy Biomu 2**).</span>
  - <span style="color:#c62828;">**Pusty Poziom Bazowy pod Docelowy Level Design (`Assets/Scenes/Biome1_EmptyLayout.unity`, generator `EmptyLayoutLevelBuilder`):** Czysta, grywalna baza poziomu odwzorowująca 1:1 dostarczony schemat 29 pokoi (skala 1 kratka = 3 kafelki Unity, ściany działowe 2 kafelki grubości, wymiar mapy 456×132 kafelki) bez przeszkód, platform, wrogów ani zagadek. Zbudowana na inteligentnym **`Biome1_RuleTile`** (`BiomeAutoRuleTile` — 20 reguł autotilingu: trawa, sufity, ściany, cienkie platformy i filary, narożniki wewnętrzne z mchem; gotowa paleta `Assets/Tiles/Biome1_Palette.prefab` + generator `BiomeRuleTileBuilder`), zawiera `CompositeCollider2D` + `ShadowCaster2D`, 31 otwartych przejść (wszystkie niebieskie i pomarańczowe) oraz wyłącznie **2 zamknięte drzwi `VerticalDoor`** dla czerwonych przejść (`Door_Start_WestLocked` i `Door_BossApproach_Locked`), bezszwowe 5-warstwowe tło paralaksy `Normal BG` (z synchronicznym przedłużeniem nieba i głębi lasu), 29 stref `MapRoomZone` (Mapa Świata + Fog of War), `WorldBoundsDarknessMask2D` (poprawiony pod Unity 6 D3D11), `DynamicVisibility2D`, `AtmospherePostProcess`, `CoopCamera`, graczy Kuro/Shiro na punkcie Start, `GameSystemsUI` oraz czysto edytorskie znaczniki `BlueprintMarkerGizmo` (Start, Double Jump, Boss Fight, Koniec). Generator dostępny w menu Unity: `CatPlatformer -> Build Empty Layout Level (Biome1_EmptyLayout)`.</span>
  - <span style="color:#c62828;">*Planowane kolejne biomy (rozbudowa w lewo/dół na tej samej scenie `WorldMap.unity`):* (2) *Szepczące Wieże Wiatraków* (odblokowanie Dasha, kruche ściany, generatory wiatru, Duch Wiatru, boss *Matriarchini Sów Wichru*), (3) *Katakumby Zmierzchu* (głębokie ciemności, kapliczki strzał specjalnych, sklep *Noita* w bezpiecznej strefie), (4) *Kuźnia Żaru* (palne bariery, złożone zagadki kooperacyjne, finałowa arena).</span>

## 7. Interfejs Użytkownika (UI) i UX
- **Cele projektu UI:** Minimalizm i maksymalna czytelność podczas dynamicznej rozgrywki kooperacyjnej. Interfejs nie może zasłaniać akcji na ekranie, zwłaszcza przy oddalonej kamerze lub w trybie podzielonego ekranu.
- **Elementy HUD:**
  - Paski zdrowia i staminy dla obu graczy (umieszczone w przeciwległych górnych rogach ekranu: lewy górny dla Gracza 1, prawy górny dla Gracza 2)<span style="color:#c62828;">, wraz ze statusem odliczania `DOWNED` oraz oznaczeniem `[PAD]` przy grze na kontrolerze</span>.
  - Wspólny licznik monet.
  - Ikony <span style="color:#c62828;">/ znaczniki</span> odblokowanych umiejętności aktywnych <span style="color:#c62828;">oraz aktualnego typu strzały</span>.
  - **Wskaźniki diegetyczne (w świecie gry):** Wizualizacja naciągu łuku, informacja zwrotna o aktywacji przełącznika (np. kryształ/tarcza zmieniająca kolor po trafieniu strzałą), <span style="color:#c62828;">unoszące się podpowiedzi `[E]`/`[Enter]`/`[Y]` (`InteractionPromptUI`), prototypowe dopiski `WorldObjectLabel` nad wszystkimi 29 interaktywnymi prefabami (przełączane globalnie klawiszem `F9` lub z Menu Pauzy), pasek odliczania wskrzeszenia, animowane rączki dźwigni, wykrzykniki `!` nad zaalarmowanymi wrogami, obracająca się aura polarności bossa, szczelina w podłodze + unoszący się pył/iskry zapowiadające kolce z ziemi,</span> oraz pasek zdrowia bossa u dołu ekranu podczas starcia <span style="color:#c62828;">(`BossHealthBarUI` ze znacznikiem aktualnej tarczy Kuro/Shiro i opóźnionym paskiem obrażeń)</span>.
- **Przepływ użytkownika (User Flow):** Menu Główne (wybór konfiguracji sterowania: dzielona klawiatura / <span style="color:#c62828;">klawiatura+pad / dwa</span> kontrolery <span style="color:#c62828;">/ panel LAN Co-op i głośność audio</span>) → Rozgrywka → Menu Pauzy (ustawienia, <span style="color:#c62828;">głośność SFX, przełącznik etykiet `F9`, powrót do Menu Głównego,</span> mapa świata Metroidvanii, powrót do checkpointu).

## 8. Doświadczenie Gracza (UX)
- **Krzywa nauki i trudności:** Gra wprowadza mechaniki stopniowo – od prostych zagadek jednoosobowych (nauka wbijania strzał i rykoszetów), przez wymagające łamigłówki kooperacyjne, aż po złożone sekcje platformowe i walki z bossami.
- **Komunikacja między graczami:** Konstrukcja zagadek ma w naturalny sposób zachęcać graczy siedzących obok siebie do rozmowy, planowania kolejności ruchów i wspólnego eksperymentowania z fizyką strzał.
- **Balans frustracji i satysfakcji:** Częste checkpointy przed trudniejszymi sekcjami platformowymi<span style="color:#c62828;">, 10-sekundowe okno kooperacyjnego wskrzeszenia (Revive),</span> oraz brak nadmiernych kar za nieudane próby rozwiązania zagadki.

## 9. Kierunek Audiowizualny (Art & Audio Direction)
- **Styl graficzny:** 64x64 Pixel Art.
- **Kluczowe wytyczne wizualne:** Wysoki kontrast między tłem, elementami interaktywnymi (przełączniki, platformy, ściany rykoszetowe) a postaciami graczy. Każdy z dwóch bohaterów musi mieć wyraźnie rozpoznawalną sylwetkę i paletę barw, by nie zgubić ich w trakcie szybkiej akcji. <span style="color:#c62828;">Wzmocnione o jednolitą typografię dark-fantasy **Cormorant Unicase** (`GameFontUtility`), lokalne maski ciemności z miękkimi krawędziami (`SoftDarknessMask2D`), maskę izolacji granic mapy (`WorldBoundsDarknessMask2D`), subtelną dynamiczną widoczność linii wzroku (`DynamicVisibility2D`), promienie światła (`SunbeamGodRays2D`), płynącą mgłę (`ScrollingMist2D`), pyłki/świetliki/żar (`AmbientAtmosphere2D`), paralaksę tła (`ParallaxBackground2D`), delikatny URP HDR Bloom + dynamiczną Winietę, dynamiczne światło i cienie 2D, Squash & Stretch, Hitstop i mikro wstrząsy kamery.</span>
- **Kierunek dźwiękowy:**
  - Czytelne efekty dźwiękowe (SFX) komunikujące stany rozgrywki: głuchy stukot wbijającej się w ścianę strzały, metaliczny brzdęk rykoszetu, kliknięcie aktywowanego przełącznika oraz sygnały dźwiękowe ataków bossów. <span style="color:#c62828;">*(Zaimplementowano przez `AudioManager` z 29 slotami SFX i proceduralnym fallbackiem retro gotowym do podmiany własnymi plikami `.wav`/`.ogg`.)*</span>
  - Ścieżka dźwiękowa dopasowana do tempa – spokojniejsza i tajemnicza podczas eksploracji i zagadek, dynamiczna podczas walk z bossami <span style="color:#c62828;">*(zaimplementowano przez płynny crossfade `AudioManager.PlayExplorationMusic()` / `PlayBossMusic()`)*.</span>

---

## <span style="color:#c62828;">10. Lista Przeciwników i Bossów z Drzewem Zachowania (Behavior Trees)</span>
<span style="color:#c62828;">Poniżej zestawiono wszystkich zaimplementowanych oraz planowanych przeciwników i bossów wraz z ich statystykami bazowymi, słabymi punktami oraz pełnym drzewem zachowania (Behavior Tree / Maszyną Stanów AI).</span>

### <span style="color:#c62828;">10.1. Zwykły Przeciwnik Naziemny – `PatrolEnemy` *(Zaimplementowany)*</span>
- <span style="color:#c62828;">**Prefab / Skrypt:** `Assets/Prefabs/Enemies/PatrolEnemy.prefab` (`PatrolEnemy.cs`)</span>
- <span style="color:#c62828;">**Statystyki bazowe:** `50 HP` | Patrol `2.6 u/s` | Pościg `4.6 u/s` | Doskok `10.5 u/s` | Obrażenia: `20` (kontakt) / `25` (doskok) | Respawn przy Checkpoincie: `TAK`</span>
- <span style="color:#c62828;">**Słaby punkt / Kontra:** Wrażliwy ze wszystkich stron; podczas telegrafu (`0.38s`) łatwo przeskoczyć nad nim lub zastrzelić go przed doskokiem.</span>

```text
[PatrolEnemy — Korzeń (Selector)]
├── [Warunek: HP <= 0] ──► (Dead: wyłącz kolider, zanikanie, czekaj na reset Checkpointu)
├── [Stan: Alert (0.22s)] ──► Zatrzymaj się + Pokaż '!' + Dźwięk alarmu ──► Przejdź do [Chase]
├── [Stan: Windup (0.38s)] ──► Zatrzymaj się + Obróć do celu + Bursztynowy błysk + '!' ──► [Lunge]
├── [Stan: Lunge (0.30s)] ──► Szybki doskok (10.5 u/s) + mały podskok + kurz
│   └── [Ściana lub krawędź przepaści LUB koniec czasu] ──► [Recover (0.45s)]
├── [Stan: Recover (0.45s)] ──► Wyhamowanie (okno na kontrę gracza) + Cooldown 1.25s
│   ├── [Cel żywy i < 11.5u] ──► [Chase]
│   └── [Cel uciekł] ──► [ReturnToPatrol]
├── [Stan: Chase]
│   ├── [Cel martwy / powalony / > 11.5u / różnica Y > 4.5u przez 1.4s] ──► [ReturnToPatrol]
│   ├── [Dystans X <= 3.2u ORAZ brak przepaści/ściany ORAZ Cooldown == 0] ──► [Windup]
│   └── [W przeciwnym razie] ──► Biegnij do celu (4.6 u/s), zatrzymaj się przed przepaścią
└── [Stan: Patrol / ReturnToPatrol]
    ├── [Gracz w zasięgu 7.5u z czystą linią wzroku LUB trafienie strzałą] ──► [Alert]
    └── [Brak gracza] ──► Patroluj A ↔ B (2.6 u/s), zawracaj przy ścianach i krawędziach
```

### <span style="color:#c62828;">10.2. Przeciwnik Latający – `FlyingEnemy` *(Zaimplementowany — 2 tryby ataku)*</span>
- <span style="color:#c62828;">**Prefab / Skrypt:** `Assets/Prefabs/Enemies/FlyingEnemy.prefab` (`FlyingEnemy.cs`)</span>
- <span style="color:#c62828;">**Statystyki bazowe:** `40 HP` | Patrol `3.2 u/s` | Pościg `4.8 u/s` | Pikowanie `11.5 u/s` lub Kula Energii `6.8 u/s` | Obrażenia: `20` (kontakt) / `25` (pikowanie) / `18` (kula) | Respawn: `TAK`</span>
- <span style="color:#c62828;">**Słaby punkt / Kontra:** Podczas telegrafu (`0.45s`) zamraża ostatnią pozycję celu — wystarczy odskoczyć na bok w chwili błysku, a następnie trafić go z łuku w fazie `Recover`.</span>

```text
[FlyingEnemy — Korzeń (Selector)]
├── [Warunek: HP <= 0] ──► (Dead: wyłącz trigger, zanikanie, czekaj na reset Checkpointu)
├── [Stan: Alert (0.25s)] ──► Obróć do gracza + Pokaż '!' + Dźwięk alarmu ──► [Reposition]
├── [Stan: Reposition]
│   ├── [Cel uciekł > 14u lub powalony] ──► [ReturnToPatrol]
│   ├── [Tryb DiveSwoop]: Leć nad gracza (Y + 2.8u, bok ±2.2u)
│   ├── [Tryb RangedProjectile]: Utrzymuj dystans (5.5u) i wysokość (Y + 2.4u)
│   └── [W zasięgu ORAZ Cooldown == 0] ──► [Telegraph]
├── [Stan: Telegraph (0.45s)] ──► Zapamiętaj ostatnią pozycję gracza + Drganie + Złoty błysk + '!'
│   ├── [Tryb == DiveSwoop (domyślny)] ──► [DiveSwoop]
│   └── [Tryb == RangedProjectile] ──► Wystrzel świecącą kulę (BossProjectile) ──► [Recover]
├── [Stan: DiveSwoop (max 0.75s)] ──► Szybkie pikowanie (11.5 u/s) w zapamiętany punkt (+1.1u przelotu)
│   └── [Dotarcie do celu LUB kolizja z podłogą Ground] ──► [Recover]
├── [Stan: Recover (0.55s)] ──► Wznieś się (+2.2u) na bezpieczną wysokość + Cooldown 1.6s
│   ├── [Cel < 14u] ──► [Reposition]
│   └── [Brak celu] ──► [ReturnToPatrol]
└── [Stan: Patrol / ReturnToPatrol]
    ├── [Gracz w zasięgu 9.0u bez ściany pomiędzy LUB trafienie strzałą] ──► [Alert]
    └── [Brak gracza] ──► Lataj płynnie A ↔ B z falowaniem (hover bobbing), ignorując platformy
```

### <span style="color:#c62828;">10.3. Opancerzony Przeciwnik z Tarczą – `ShieldedEnemy` *(Zaimplementowany)*</span>
- <span style="color:#c62828;">**Prefab / Skrypt:** `Assets/Prefabs/Enemies/ShieldedEnemy.prefab` (`ShieldedEnemy.cs`)</span>
- <span style="color:#c62828;">**Statystyki bazowe:** `100 HP` | Tarcza frontowa: `0 dmg` od przodu, `100% dmg` od tyłu | Szarża z podrzuceniem gracza w górę | Respawn: `TAK`</span>
- <span style="color:#c62828;">**Słaby punkt / Kontra:** Wymusza współpracę co-op — jeden kot przyciąga uwagę tarczy z przodu, gdy drugi strzela w plecy lub odbija strzałę za plecy od lustra.</span>

```text
[ShieldedEnemy — Korzeń (Selector)]
├── [Przerwanie trafieniem TakeHit()]
│   ├── [Atak od FRONTU (zgodny z kierunkiem tarczy)] ──► 0 dmg + Iskry + Dźwięk tarczy (blok!)
│   └── [Atak od TYŁU] ──► Pełne obrażenia + Hitstop (NIE przerywa bieżącego stanu AI!)
├── [Warunek: HP <= 0] ──► (Dead: wyłącz kolider, zanikanie, czekaj na reset Checkpointu)
├── [Stan: Prepare] ──► Zatrzymaj się + Obróć twarzą do 1. zauważonego gracza + Pokaż '!' ──► [Charge]
├── [Stan: Charge] ──► Szarża z dużą prędkością (max dystans lub do ściany)
│   ├── [Kontakt z graczem] ──► Obrażenia + Podrzucenie gracza w górę (chargePushUpForce)
│   └── [Koniec dystansu LUB ściana] ──► [ReturnToPatrol]
├── [Stan: ReturnToPatrol] ──► Wracaj do odcinka [A, B] (nadal reaguje na gracza w zasięgu!)
└── [Stan: Patrol]
    ├── [Gracz w zasięgu wykrywania i tolerancji Y] ──► [Prepare]
    └── [Brak gracza] ──► Patroluj poziomo A ↔ B z ochroną krawędzi
```

### <span style="color:#c62828;">10.4. Boss Biomu 1 – *Chimera Zmierzchu (`TwinPhaseBoss`)* *(Zaimplementowany)*</span>
- <span style="color:#c62828;">**Prefab / Skrypt:** `Assets/Prefabs/Enemies/TwinPhaseBoss.prefab` (`TwinPhaseBoss.cs`, `GroundSpikeHazard.cs`, `BossProjectile.cs`, `BossHealthBarUI.cs`)</span>
- <span style="color:#c62828;">**Statystyki bazowe:** `500 HP` | Faza 2 (Enrage) poniżej `50% HP` | Tarcza Polarności: **Kuro (P1 – Błękit)** ↔ **Shiro (P2 – Złoto)** | Zmiana polarności co `8.5s` (Faza 1) / `6.0s` (Faza 2)</span>
- <span style="color:#c62828;">**Warunek startu i resetu:** Startuje **wyłącznie gdy OBAJ gracze wejdą do `BossArena_CameraLockZone`** (zatrzaskuje `BossArena_EntranceGate`, włącza muzykę bossa i pasek HP). Śmierć obu kotów czysto resetuje HP, pozycję, kolce, bramy i muzykę. Pokonanie bossa aktywuje **`DoubleJumpShrine`**, otwiera skrót `BossReturnShortcutDoor` do Hubu i odblokowuje `ShrineDoor_Back`.</span>

```text
[TwinPhaseBoss — Korzeń (Selector)]
├── [Stan: Idle (przed walką)]
│   ├── [Strzał z zewnątrz areny] ──► Zablokowany (0 dmg — nie można sprowokować spoza bramy!)
│   └── [OBAJ gracze w BossArena_CameraLockZone] ──► Zamknij EntranceGate + Muzyka Bossa + Pokaż BossHUD ──► [Combat]
├── [Obsługa obrażeń (TakeHit)]
│   ├── [Strzała od kota ZGODNEGO z aktywną tarczą (Kuro/Shiro)] ──► Pełne obrażenia + Hitstop
│   └── [Strzała od drugiego kota] ──► 0 dmg + Odbicie + Iskry (ten kot musi unikać ataków!)
├── [Reset przy Wipe / wyjściu poza arenę] ──► Otwórz EntranceGate + Wyczyść kolce + 500 HP + Muzyka eksploracji ──► [Idle]
├── [Warunek: HP <= 0] ──► Eksplozja cząsteczek + Otwórz bramy + Aktywuj DoubleJumpShrine + Otwórz skrót do Hubu
└── [Stan: Combat (Parallel)]
    ├── [Wątek 1: Tarcza Polarności] ──► Co 8.5s (F1) / 6.0s (F2): Błysk + Fala iskier ──► Zamień Kuro ↔ Shiro
    ├── [Wątek 2: Ruch nad areną] ──► Lewitacja między arenaMinX..arenaMaxX z falowaniem (szybciej w F2)
    └── [Wątek 3: Ataki (Selector Fazy)]
        ├── [Faza 1 (HP > 50%) — co 2.6s]:
        │   ├── Kolce z ziemi (GroundSpikeHazard) celowane w NIEATAKUJĄCEGO kota (0.95s diegetycznego telegrafu: szczelina + pył + drżący czubek)
        │   └── Okresowe kule energii (BossProjectile) w gracza na górnych platformach fazowych
        └── [Faza 2 Enrage (HP <= 50%) — co 1.85s]:
            ├── Sekwencyjne fale kolców biegnące przez całą szerokość podłogi areny
            ├── Podwójne/szybsze kolce pod nieatakującym kotem
            └── Szybsze kule energii zmuszające oba koty do ciągłego przeskakiwania między platformami fazowymi i StickySurface
```

### <span style="color:#c62828;">10.5. Planowani Przeciwnicy i Bossowie (Biomy 2–4)</span>
- <span style="color:#c62828;">**Duch Wiatru – `WindSpiritEnemy` *(Planowany – Biom 2)*:** Reużywa gotowy `WindGenerator.TriggerSingleGust()`.</span>

```text
[WindSpiritEnemy (Planowany)]
├── [Patrol w powietrzu] ──► Unoszenie nad przepaściami i platformami
└── [Gracz w zasięgu] ──► Ustaw kierunek podmuchu ──► Telegraph (0.65s bursztynowy błysk) ──► Podmuch wiatru (spycha skoki i zakrzywia strzały!) ──► Cooldown
```

- <span style="color:#c62828;">**Przyszli Bossowie (koncepty do kolejnych biomów):**</span>
  - <span style="color:#c62828;">**Strażnik Lustrzanej Egidy (*Biom 2/3*):** `Idle → Ochrona frontalna → Gracze obracają RotatableMirrors na arenie → Rykoszet w plecy rozbija pancerz → Faza ogłuszenia (okno DPS) → Atak laserowy/rykoszetowy`.</span>
  - <span style="color:#c62828;">**Matriarchini Sów Wichru (*Biom 2*):** `Lot pod sufitem → Podmuchy WindGenerator zdmuchujące z platform → Przyzwanie 2 totemów (DualPlayerArrowTrigger) → Zbicie na ziemię (okno DPS) → Faza 2: wir wiatru zmieniający kierunek`.</span>
  - <span style="color:#c62828;">**Strażnik Kuźni (*Biom 4*):** `Tarcza z kruchego kamienia (wymaga Dasha jednego kota) + 2 płyty naciskowe (Heavy Arrow) otwierające zawory lawy → Odsłonięcie rdzenia (okno DPS) → Faza 2: ogniste fale i palne barykady`.</span>

---

## <span style="color:#c62828;">11. Dokumentacja Techniczna – Katalog Prefabów (`Assets/Prefabs/`)</span>
<span style="color:#c62828;">Wszystkie wielokrotnego użytku obiekty rozgrywki, przeciwnicy, efekty atmosferyczne i systemy rdzeniowe są spakowane jako prefaby i posegregowane w 9 logicznych folderach pod `Assets/Prefabs/`, aby maksymalnie przyspieszyć budowanie kolejnych biomów. Wszystkie interaktywne prefaby posiadają komponent `WorldObjectLabel` (przełączany klawiszem `F9` lub z Menu Pauzy).</span>

### <span style="color:#c62828;">11.1. `Core/` (Fundamenty sceny i postacie graczy)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Kluczowe skrypty</span> | <span style="color:#c62828;">Zastosowanie i rola w Level Designie</span> |
|---|---|---|
| <span style="color:#c62828;">`Player1_Kuro.prefab`</span> | <span style="color:#c62828;">`PlayerController`, `PlayerArrowShooter`, `PlayerVitals`, `PlayerJuiceVisuals`, `PlayerAnimatorBridge`, `InteractionPromptUI`, `PlayerLightAura`</span> | <span style="color:#c62828;">Grywalny Gracz 1 (Czarny kot – Kuro). Domyślnie WASD / Pad #1, `playerNumber = 1`, pełne animacje proceduralne + łuk 360° + gotowy mostek Animatora oraz błękitna aura `PlayerLightAura`.</span> |
| <span style="color:#c62828;">`Player2_Shiro.prefab`</span> | <span style="color:#c62828;">`PlayerController`, `PlayerArrowShooter`, `PlayerVitals`, `PlayerJuiceVisuals`, `PlayerAnimatorBridge`, `InteractionPromptUI`, `PlayerLightAura`</span> | <span style="color:#c62828;">Grywalny Gracz 2 (Biały kot – Shiro). Domyślnie Strzałki / Pad #2, `playerNumber = 2`, pełne animacje proceduralne + łuk 360° + gotowy mostek Animatora oraz złota aura `PlayerLightAura`.</span> |
| <span style="color:#c62828;">`CoopCamera.prefab`</span> | <span style="color:#c62828;">`CoopSplitScreenCamera`</span> | <span style="color:#c62828;">Główna kamera 2D URP z kadrem Celeste/Hollow Knight (`6.8–9.5`), Aim Look-Ahead, bezszwowym skośnym Split-Screenem (`_splitBlend`), obsługą `CameraLockZone` i wstrząsami ekranu.</span> |
| <span style="color:#c62828;">`GameSystemsUI.prefab`</span> | <span style="color:#c62828;">`CoopHUD`, `PauseMenuController`, `MainMenuController`, `WorldMapUI`, `AudioManager`, `HitstopManager`, `BossHealthBarUI`, `SoloDevTester`</span> | <span style="color:#c62828;">Kompletny obiekt HUD, Menu, Mapy z Fog of War, Audio, Hitstop, Paska Bossa i narzędzia Solo Dev — wrzuć raz na każdą grywalną scenę.</span> |
| <span style="color:#c62828;">`CameraLockZone.prefab`</span> | <span style="color:#c62828;">`CameraLockZone`</span> | <span style="color:#c62828;">Strefa trigger blokująca kadr kamery w zamkniętych pokojach z zagadkami lub na arenach bossów (`lockedOrthoSize`, `requireBothPlayers`).</span> |
| <span style="color:#c62828;">`MapRoomZone.prefab`</span> | <span style="color:#c62828;">`MapRoomZone`</span> | <span style="color:#c62828;">Strefa definiująca jeden pokój na Mapie Świata `WorldMapUI` (odkrywanie Mgły Wojny po wejściu, kolor ramki wg `RoomType`, ikony Checkpoint/Kapliczka/Sklep/Boss, bez napisów nazw pokojów).</span> |
| <span style="color:#c62828;">`LightingZone2D.prefab`</span> | <span style="color:#c62828;">`LightingZone2D`</span> | <span style="color:#c62828;">Strefa oświetlenia płynnie zmieniająca klimat `Global Light 2D`, winietę i nastrój Post-Processingu (w Split-Screenie niezależnie per kamera P1 i P2 przez `RenderPipelineManager.beginCameraRendering`) oraz przełączająca `PlayerLightAura` wchodzących kotów (`ForceOn` / `ForceOff` / `KeepDefault`).</span> |
| <span style="color:#c62828;">`AtmospherePostProcess.prefab`</span> | <span style="color:#c62828;">`AtmospherePostProcessController`, `Volume`</span> | <span style="color:#c62828;">Globalny kontroler URP Post-Processing (delikatny HDR Bloom na światłach/efektach + kinowa Winieta i subtelna gradacja koloru reagująca na strefy).</span> |

### <span style="color:#c62828;">11.2. `Enemies/` (Przeciwnicy i Bossowie)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Kluczowe skrypty</span> | <span style="color:#c62828;">Zastosowanie i rola w Level Designie</span> |
|---|---|---|
| <span style="color:#c62828;">`PatrolEnemy.prefab`</span> | <span style="color:#c62828;">`PatrolEnemy`</span> | <span style="color:#c62828;">Naziemny wróg z aktywnym AI: Patrol A ↔ B → `!` Alert → Pościg z ochroną krawędzi → telegrafowany Doskok → Recover; odradza się przy Checkpoincie.</span> |
| <span style="color:#c62828;">`FlyingEnemy.prefab`</span> | <span style="color:#c62828;">`FlyingEnemy`</span> | <span style="color:#c62828;">Latający wróg z `!` Alert i 2 trybami w Inspektorze: `DiveSwoop` (domyślne pikowanie z telegrafem) oraz `RangedProjectile` (strzał świecącą kulą energii); odradza się przy Checkpoincie.</span> |
| <span style="color:#c62828;">`ShieldedEnemy.prefab`</span> | <span style="color:#c62828;">`ShieldedEnemy`</span> | <span style="color:#c62828;">Opancerzony wróg z tarczą od przodu (`0 dmg` z przodu, pełne obrażenia w plecy), AI Patrol → Prepare `!` → Charge → Return; odradza się przy Checkpoincie.</span> |
| <span style="color:#c62828;">`TwinPhaseBoss.prefab`</span> | <span style="color:#c62828;">`TwinPhaseBoss`</span> | <span style="color:#c62828;">Boss Biomu 1 (*Chimera Zmierzchu*): tarcza polarności Kuro/Shiro, kolce z ziemi z nieinwazyjnym telegrafem, Faza 2 z falami kolców i kulami, zamykanie bramy i auto-reset przy wipe.</span> |

### <span style="color:#c62828;">11.3. `Surfaces/` (Powierzchnie i ściany środowiskowe)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Kluczowe skrypty</span> | <span style="color:#c62828;">Zastosowanie i rola w Level Designie</span> |
|---|---|---|
| <span style="color:#c62828;">`StickySurface.prefab`</span> | <span style="color:#c62828;">`ArrowStickySurface`</span> | <span style="color:#c62828;">Ciepła ściana z drewna/korka, w którą strzały MOGĄ się wbijać i służyć jako jednostronne platformy do wspinaczki.</span> |
| <span style="color:#c62828;">`NeutralWall.prefab`</span> | <span style="color:#c62828;">`NeutralSurface`, `ShadowCaster2D`</span> | <span style="color:#c62828;">Ciemna kamienna ściana rzucająca cienie 2D; strzały nie wbijają się w nią (odskakują i znikają), z opcjonalną flagą `canBePierced` dla Strzały Przebijającej.</span> |
| <span style="color:#c62828;">`BreakableWall.prefab`</span> | <span style="color:#c62828;">`BreakableWall`, `ShadowCaster2D`</span> | <span style="color:#c62828;">Popękana ściana rzucająca cień 2D, rozbijana Dashem gracza (opcjonalnie Ciężką/Przebijającą strzałą) do ukrywania sekretów i skrótów Metroidvanii.</span> |
| <span style="color:#c62828;">`FlammableBarrier.prefab`</span> | <span style="color:#c62828;">`FlammableObject`</span> | <span style="color:#c62828;">Drewniana/pnączowa barykada, która zapala się i spala po trafieniu Strzałą Ognistą.</span> |
| <span style="color:#c62828;">`ReflectiveSurface.prefab`</span> | <span style="color:#c62828;">`ArrowReflectiveSurface`</span> | <span style="color:#c62828;">Statyczne cyjanowe lustro odbijające lecące strzały oraz kropki podglądu trajektorii.</span> |
| <span style="color:#c62828;">`RotatableMirror.prefab`</span> | <span style="color:#c62828;">`ArrowReflectiveSurface`, `RotatableMirror`</span> | <span style="color:#c62828;">Interaktywne lustro obracane przez graczy co `45°` (lub inne kąty) przyciskiem Interakcji albo zdalnym triggerem.</span> |

### <span style="color:#c62828;">11.4. `PhaseBlocks/` (Asymetryczne bloki Kuro i Shiro)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Kluczowe skrypty</span> | <span style="color:#c62828;">Zastosowanie i rola w Level Designie</span> |
|---|---|---|
| <span style="color:#c62828;">`KuroPlatform.prefab`</span> | <span style="color:#c62828;">`PlayerPhaseBlock`</span> | <span style="color:#c62828;">Solidna platforma WYŁĄCZNIE dla Gracza 1 (Kuro); Shiro spada przez nią na wylot. Przełączalna przez `ITriggerable`.</span> |
| <span style="color:#c62828;">`ShiroPlatform.prefab`</span> | <span style="color:#c62828;">`PlayerPhaseBlock`</span> | <span style="color:#c62828;">Solidna platforma WYŁĄCZNIE dla Gracza 2 (Shiro); Kuro spada przez nią na wylot. Przełączalna przez `ITriggerable`.</span> |
| <span style="color:#c62828;">`KuroBarrier.prefab`</span> | <span style="color:#c62828;">`PlayerPhaseBlock`</span> | <span style="color:#c62828;">Półprzezroczysta niebieska bariera przepuszczająca swobodnie Kuro i blokująca drogę Shiro.</span> |
| <span style="color:#c62828;">`ShiroBarrier.prefab`</span> | <span style="color:#c62828;">`PlayerPhaseBlock`</span> | <span style="color:#c62828;">Półprzezroczysta złota bariera przepuszczająca swobodnie Shiro i blokująca drogę Kuro.</span> |

### <span style="color:#c62828;">11.5. `Triggers/` (Przełączniki, płyty i tarcze strzeleckie)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Kluczowe skrypty</span> | <span style="color:#c62828;">Zastosowanie i rola w Level Designie</span> |
|---|---|---|
| <span style="color:#c62828;">`InteractiveLever.prefab`</span> | <span style="color:#c62828;">`InteractableSwitch`</span> | <span style="color:#c62828;">Fizyczna dźwignia z animowaną rączką przełączana Interakcją (`E`/`Enter`/`Y`); obsługuje tryb jednorazowy i czasowy auto-reset; steruje każdym `ITriggerable`.</span> |
| <span style="color:#c62828;">`PressurePlate.prefab`</span> | <span style="color:#c62828;">`PressurePlate`</span> | <span style="color:#c62828;">Płyta naciskowa reagująca na wagę (`requiredWeight = 1.2` domyślnie: wymaga obu kotów lub 1 Ciężkiej Strzały).</span> |
| <span style="color:#c62828;">`ArrowToggleTrigger.prefab`</span> | <span style="color:#c62828;">`ArrowToggleTrigger`</span> | <span style="color:#c62828;">Tarcza strzelecka przełączająca podpięte bramy/platformy; wymusza celowanie z trajektorią (`requireTrajectoryAim`) i opcjonalnie odbicie od lustra (`requireRicochetBounce`).</span> |
| <span style="color:#c62828;">`DualPlayerArrowTrigger.prefab`</span> | <span style="color:#c62828;">`DualPlayerArrowTrigger`</span> | <span style="color:#c62828;">Kooperacyjna tarcza wymagająca trafień ZARÓWNO przez Kuro, jak i Shiro (opcjonalnie w zadanym oknie czasowym).</span> |

### <span style="color:#c62828;">11.6. `Mechanisms/` (Bramy, platformy, trampoliny, wiatr i pochodnie)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Kluczowe skrypty</span> | <span style="color:#c62828;">Zastosowanie i rola w Level Designie</span> |
|---|---|---|
| <span style="color:#c62828;">`MovingPlatform.prefab`</span> | <span style="color:#c62828;">`MovingPlatform`</span> | <span style="color:#c62828;">Kinematyczna platforma poruszająca się między punktami A ↔ B, przewożąca graczy (i wbite strzały po dodaniu `ArrowStickySurface`); obsługuje `workingTime` i triggery.</span> |
| <span style="color:#c62828;">`OneWayPlatform.prefab`</span> | <span style="color:#c62828;">`OneWayPlatform`, `PlatformEffector2D`</span> | <span style="color:#c62828;">Platforma pozwalająca wskakiwać od dołu (bez uderzania głową), z automatycznym skalowaniem kolizji (`autoTiling`), opcjonalnym zeskakiwaniem w dół, przelotem strzał od spodu oraz opcjonalną aktywacją po triggerze (`ITriggerable` + `INetSyncable`, domyślnie `requireTrigger = false`, z opcją `invertTrigger` i `hideCompletelyWhenDisabled`); łączy się z `PlayerPhaseBlock` i `MovingPlatform`.</span> |
| <span style="color:#c62828;">`VerticalDoor.prefab`</span> | <span style="color:#c62828;">`VerticalDoor`, `ShadowCaster2D`</span> | <span style="color:#c62828;">Przesuwna brama rzucająca ruchomy cień 2D; obsługuje `startOpen` (np. brama wejściowa areny bossa lub drzwi zamykane po użyciu kapliczki) oraz trwałe otwarcie (`workingTime = 0`).</span> |
| <span style="color:#c62828;">`JumpPad.prefab`</span> | <span style="color:#c62828;">`JumpPad`</span> | <span style="color:#c62828;">Sprężynowa trampolina wybijająca graczy wzdłuż `transform.up`, resetująca zdolności powietrzne i blokadę Wall Jumpa; przełączalna przez `ITriggerable`.</span> |
| <span style="color:#c62828;">`WindGenerator.prefab`</span> | <span style="color:#c62828;">`WindGenerator` + dziecko `WindZone2D`</span> | <span style="color:#c62828;">Modularna dmuchawa z trybami `AlwaysOn`, `TriggerOnly` oraz `Pulsed` (Telegraf → Podmuch); gotowa do ponownego użycia w przyszłych wrogach wiatrowych.</span> |
| <span style="color:#c62828;">`WindZone.prefab`</span> | <span style="color:#c62828;">`WindZone2D`</span> | <span style="color:#c62828;">Samodzielna strefa kierunkowego wiatru spychająca graczy (Dash ją przebija) i zakrzywiająca lecące strzały wraz z podglądem trajektorii.</span> |
| <span style="color:#c62828;">`Torch2D.prefab`</span> | <span style="color:#c62828;">`TorchLight2D`, `WorldObjectLabel`</span> | <span style="color:#c62828;">Migocząca pochodnia/koksownik 2D rzucający cienie; domyślnie płonie (`startLit = true`), a przy `startLit = false` daje się zapalić przez Interakcję (`E`/`Enter`/`Y`), `FireArrow` lub `ITriggerable`.</span> |

### <span style="color:#c62828;">11.7. `Hazards/` (Pułapki i strefy śmierci)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Kluczowe skrypty</span> | <span style="color:#c62828;">Zastosowanie i rola w Level Designie</span> |
|---|---|---|
| <span style="color:#c62828;">`HazardSpikes.prefab`</span> | <span style="color:#c62828;">`HazardZone`</span> | <span style="color:#c62828;">Statyczne kolce środowiskowe zadające obrażenia kontaktowe i odrzut (opcjonalnie z natychmiastowym respawnem).</span> |
| <span style="color:#c62828;">`GroundSpikeTrap.prefab`</span> | <span style="color:#c62828;">`GroundSpikeHazard`</span> | <span style="color:#c62828;">Wyrastające z ziemi kolce (używane m.in. przez Bossa) z nieinwazyjnym diegetycznym telegrafem (świecąca szczelina + cząsteczki kurzu/iskier + drżący czubek).</span> |
| <span style="color:#c62828;">`KillZone.prefab`</span> | <span style="color:#c62828;">`HazardZone` (`instantKill = true`)</span> | <span style="color:#c62828;">Strefa przepaści / lawy umieszczana pod poziomem, natychmiastowo resetująca obu graczy do aktywnego Checkpointu.</span> |

### <span style="color:#c62828;">11.8. `Progression/` (Checkpointy, Kapliczki i Znajdźki)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Kluczowe skrypty</span> | <span style="color:#c62828;">Zastosowanie i rola w Level Designie</span> |
|---|---|---|
| <span style="color:#c62828;">`Checkpoint.prefab`</span> | <span style="color:#c62828;">`Checkpoint` + `Point Light 2D`</span> | <span style="color:#c62828;">Świecące ognisko zapisu aktualizujące wspólny punkt odrodzenia (z rozsunięciem bocznym graczy), leczące oba koty, odnawiające ładunki wskrzeszeń (`RestoreRevives`) i rozsyłające zdarzenie resetu areny i wrogów.</span> |
| <span style="color:#c62828;">`AbilityShrine.prefab`</span> | <span style="color:#c62828;">`AbilityShrine` + `Point Light 2D`</span> | <span style="color:#c62828;">Świecąca kapliczka Metroidvanii odblokowująca umiejętności ruchu (Dash, Double Jump, Wall Jump) lub strzały specjalne; obsługuje `requireBothPlayersNearby` (`bothPlayersRange`), by nie odciąć partnera za zamykanymi drzwiami.</span> |
| <span style="color:#c62828;">`WispCoin.prefab`</span> | <span style="color:#c62828;">`CoinPickup` + `Point Light 2D`</span> | <span style="color:#c62828;">Animowana, delikatnie świecąca waluta (Wisp) z obsługą zbierania wspólnego lub wyłącznie przez Kuro/Shiro, limitem czasu `workingTime`, aktywacją triggerem oraz mniejszym, animowanym dropem z wrogów i bossów.</span> |
| <span style="color:#c62828;">`HealthPickup.prefab`</span> | <span style="color:#c62828;">`HealthPickup` + `Point Light 2D`</span> | <span style="color:#c62828;">Świecąca kula lecznicza z konfigurowalną zmienną `healAmount` (ile HP odnawia), opcją leczenia obu graczy naraz (`healBothPlayers`), ochroną przed zmarnowaniem przy pełnym HP i odnawianiem po resecie na Checkpoincie.</span> |
| <span style="color:#c62828;">`ShopPedestal.prefab`</span> | <span style="color:#c62828;">`ShopPedestal` + `Point Light 2D`</span> | <span style="color:#c62828;">Diegetyczny postument Sklepu Noita z lewitującym reliktem HDR, tabliczką ceny w świecie gry i natychmiastowym zakupem ulepszeń (+25 Max HP, Stamina/Łuk, +25% Obrażeń, +1 Strzała) z trwałym zapisem w JSON.</span> |

### <span style="color:#c62828;">11.9. `Atmosphere/` (Maski Ciemności, Shadery Klimatyczne i Cząsteczki Tła)</span>
| <span style="color:#c62828;">Prefab</span> | <span style="color:#c62828;">Kluczowe skrypty / shadery</span> | <span style="color:#c62828;">Zastosowanie i rola w Level Designie</span> |
|---|---|---|
| <span style="color:#c62828;">`DarknessMaskZone2D.prefab`</span> | <span style="color:#c62828;">`DarknessMaskZone2D`, `SoftDarknessMask2D.shader`</span> | <span style="color:#c62828;">Lokalna maska ciemności z miękkimi, konfigurowalnymi krawędziami (`edgeSoftness` L/R/B/T) i dynamicznym wycinaniem kręgów światła przez wszystkie `Point Light 2D`; w 100% niezależna per pokój nawet w Split-Screenie.</span> |
| <span style="color:#c62828;">`WorldBoundsDarknessMask2D.prefab`</span> | <span style="color:#c62828;">`WorldBoundsDarknessMask2D`, `WorldBoundsDarknessMask2D.shader`</span> | <span style="color:#c62828;">Specjalna nieprzenikniona maska ciemności granic mapy (SDF na bazie `MapRoomZone` + `extraPlayableRects`), całkowicie izolująca widoczność poza terenem gry (nieprzebijana przez światła, pełna zgodność ze Split-Screenem).</span> |
| <span style="color:#c62828;">`DynamicVisibility2D.prefab`</span> | <span style="color:#c62828;">`DynamicVisibility2D`, `DynamicVisibility2D.shader`</span> | <span style="color:#c62828;">Subtelna maska dynamicznej widoczności linii wzroku (360° raycast dla P1 i P2, miękki półcień penumbra, `wallPeekMargin`), przyciemniająca elementy za ścianami, których nie widzi żaden z graczy.</span> |
| <span style="color:#c62828;">`SunbeamGodRays2D.prefab`</span> | <span style="color:#c62828;">`SunbeamGodRays2D`, `SunbeamGodRays2D.shader`</span> | <span style="color:#c62828;">Addytywne, ukośne promienie światła słonecznego/księżycowego z delikatnym migotaniem do słonecznych dziedzińców i kapliczek.</span> |
| <span style="color:#c62828;">`GroundMist2D.prefab`</span> | <span style="color:#c62828;">`GroundMist2D`, `ScrollingMist2D.shader`</span> | <span style="color:#c62828;">Dwuwarstwowa, wolno płynąca proceduralna mgła przy podłodze (FBM) do ciemnych jaskiń, Komnaty Podziału i Areny Bossa.</span> |
| <span style="color:#c62828;">`AmbientAtmosphere2D.prefab`</span> | <span style="color:#c62828;">`AmbientAtmosphere2D`</span> | <span style="color:#c62828;">Proceduralne cząsteczki atmosferyczne w 4 gotowych profilach (`SunlitDustMotes`, `MysticFireflies`, `TwilightSpores`, `BossEmbers`) reagujące z URP Bloom.</span> |
