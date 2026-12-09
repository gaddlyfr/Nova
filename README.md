# Nova

*Dawniej WinLaunch.*

Szybki launcher dla Windows 11 w stylu Spotlight / Raycast. **Alt+Spacja** — i wszystko masz pod ręką.
Natywny (C# / WPF, .NET 9), 10 motywów kolorystycznych, bez telemetrii, działa w zasobniku systemowym.

## Pobieranie

```powershell
winget install Gaddly.Nova
```

Albo ręcznie: najnowsza wersja: **[Releases](https://github.com/gaddlyfr/Nova/releases/latest)** — pobierz `Nova-<wersja>-win-x64.zip`, rozpakuj i uruchom `Nova.exe` (działa od razu, bez instalowania .NET).

Plik nie jest podpisany certyfikatem, więc przy pierwszym uruchomieniu Windows SmartScreen może pokazać ostrzeżenie: **Więcej informacji → Uruchom mimo to**.

## Co potrafi

| Wpisz | Wynik |
|---|---|
| `vsc`, `spot`, `menedzer` | Aplikacje z menu Start (także ze Sklepu) — rozmyte dopasowanie, inicjały, bez polskich znaków |
| `faktura` | Pliki i foldery z Twojego profilu (indeks Windows Search, z miniaturkami) |
| `(12,5+7.5)*3^2`, `sqrt(2)`, `20%*350`, `5!` | Kalkulator — Enter kopiuje wynik |
| `100 usd`, `250 eur na pln`, `50$` | Przelicznik walut po średnim kursie NBP (działa też offline z pamięci podręcznej) |
| `5 km na mile`, `100 f na c`, `2 gb na mb`, `90 km/h w m/s` | Przelicznik jednostek (długość, masa, objętość, powierzchnia, prędkość, czas, dane, temperatura) |
| `schowek` (albo `clip`) | Historia schowka — ostatnie 50 skopiowanych tekstów, Enter wkleja do poprzedniego okna. Tylko w pamięci, nigdy na dysku; pomija hasła z menedżerów haseł |
| `:serce`, `:ok`, `:strzalka` | Emoji i symbole (→ ≈ ± ° € ™ …) — Enter wkleja |
| `okna`, albo po prostu nazwa okna | Przełączanie między otwartymi oknami |
| `notatka kupić mleko` · `notatki` | Szybkie notatki — zapis i lista (Enter kopiuje) |
| `przypomnij 15m wyjmij pranie`, `przypomnij 18:30 trening`, `timer 5m` | Przypomnienia i minutnik — powiadomienie przy ikonie w zasobniku; `przypomnienia` pokazuje listę |
| Twoje słowa, np. `szkola`, `wiki kot` | Własne skróty (Ustawienia → Skróty): strona, plik, folder, program albo `> polecenie`; `{q}` wstawia tekst wpisany po słowie |
| `> ipconfig` | Uruchamia polecenie w wierszu poleceń |
| `g …`, `yt …`, `gh …`, `w …`, `tl …`, `mapa …` | Szukaj w Google / YouTube / GitHub / Wikipedii / Tłumaczu / Mapach |
| `github.com` | Otwiera stronę |
| `settings`, `ustawienia`, `motyw` | Okno ustawień Novy |
| `zablokuj`, `uspij`, `wylacz`, `restart`, `kosz`, `wifi`, `bluetooth`, `dzwiek` | Polecenia systemowe (wyłączanie / restart wymagają drugiego Entera) |
| `aktualizacje` | Sprawdza, czy jest nowa wersja Novy |

Nowe programy pojawiają się same — Nova obserwuje menu Start i odświeża listę aplikacji.

Pusty pasek pokazuje przypięte, a pod nimi ostatnio używane rzeczy. Często uruchamiane wyniki same wskakują wyżej.

## Ustawienia

Wpisz `settings` (albo prawy klik na ikonie w zasobniku → **Ustawienia…**):

- **Wygląd** — 10 motywów: Fiolet, Ocean, Turkus, Mięta, Bursztyn, Rubin, Róż, Grafit, Jasny i Akcent Windows (kolor z ustawień systemu). Zmienia się od razu, także ikona w zasobniku
- **Przypięte** — wyniki zawsze na górze pustego paska i wygrywające w wyszukiwaniu; kolejność ustawiasz strzałkami
- **Skróty** — własne słowa: `szkola` → strona Librusa, `proj` → folder z projektami, `wiki` → `https://pl.wikipedia.org/wiki/{q}`, `ip` → `> ipconfig`
- **Wyjątki** — ukryte wyniki, ukrywanie po słowach (np. `help`, `setup`) i foldery wykluczone z wyszukiwania plików
- **Ogólne** — skrót (Alt / Ctrl+Alt / Ctrl / Shift+Alt + Spacja), co pokazywać (pliki, kalkulator, waluty, jednostki, okna, ostatnie, Google, ścieżka pod nazwą aplikacji), historia schowka, sprawdzanie aktualizacji, uruchamianie z Windows, czyszczenie historii

## Prywatność

- Bez kont i telemetrii. Połączenia: **NBP** (kursy walut) i **GitHub** (sprawdzanie aktualizacji — można wyłączyć w ustawieniach)
- Pliki wyszukiwane lokalnie, w indeksie Windows Search
- Historia schowka tylko w pamięci (znika po zamknięciu Novy); treści oznaczone przez menedżery haseł jako prywatne są pomijane

## Skróty

- **Alt+Spacja** — pokaż / ukryj (jeśli zajęty, np. przez PowerToys Run, Nova użyje innego — zmienisz w ustawieniach)
- **↑ ↓ / PgUp PgDn** — wybór
- **Enter** — otwórz · **Ctrl+Enter** — pokaż w folderze
- **Tab** (albo **Ctrl+K**) — akcje dla zaznaczonego wyniku: uruchom jako administrator, pokaż w folderze, otwórz za pomocą…, terminal tutaj, kopiuj ścieżkę / nazwę, zamknij okno, usuń z historii…
- **Ctrl+P** — przypnij / odepnij zaznaczony wynik
- **Ctrl+H** — ukryj zaznaczony wynik (przywrócisz w ustawieniach → Wyjątki)
- **Esc** — wyczyść / zamknij
- **Ctrl+Delete** (na liście ostatnich) — usuń z historii

Ikona w zasobniku: lewy klik otwiera, prawy — menu z **Ustawieniami** i opcją **Uruchamiaj z Windows**.

## Budowanie

```powershell
dotnet build
dotnet run
# pojedynczy plik .exe:
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

Dane (ustawienia, historia, kursy, notatki, przypomnienia, log) są w `%APPDATA%\Nova`.

## Licencja

MIT — zobacz [LICENSE](LICENSE).
