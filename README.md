# Nova

*Dawniej WinLaunch.*

Szybki launcher dla Windows 11 w stylu Spotlight / Raycast. **Alt+Spacja** — i wszystko masz pod ręką.
Natywny (C# / WPF, .NET 9), ciemny motyw, bez telemetrii, działa w zasobniku systemowym.

## Co potrafi

| Wpisz | Wynik |
|---|---|
| `vsc`, `spot`, `menedzer` | Aplikacje z menu Start (także ze Sklepu) — rozmyte dopasowanie, inicjały, bez polskich znaków |
| `faktura` | Pliki i foldery z Twojego profilu (indeks Windows Search, z miniaturkami) |
| `(12,5+7.5)*3^2`, `sqrt(2)`, `20%*350`, `5!` | Kalkulator — Enter kopiuje wynik |
| `100 usd`, `250 eur na pln`, `50$` | Przelicznik walut po średnim kursie NBP (działa też offline z pamięci podręcznej) |
| `> ipconfig` | Uruchamia polecenie w wierszu poleceń |
| `g …`, `yt …`, `gh …`, `w …`, `tl …`, `mapa …` | Szukaj w Google / YouTube / GitHub / Wikipedii / Tłumaczu / Mapach |
| `github.com` | Otwiera stronę |
| `zablokuj`, `uspij`, `wylacz`, `restart`, `kosz`, `wifi`, `bluetooth`, `dzwiek` | Polecenia systemowe (wyłączanie / restart wymagają drugiego Entera) |

Pusty pasek pokazuje ostatnio używane rzeczy. Często uruchamiane wyniki same wskakują wyżej.

## Skróty

- **Alt+Spacja** — pokaż / ukryj (jeśli zajęty, np. przez PowerToys Run: **Ctrl+Alt+Spacja**)
- **↑ ↓ / PgUp PgDn** — wybór
- **Enter** — otwórz · **Ctrl+Enter** — pokaż w folderze
- **Esc** — wyczyść / zamknij
- **Ctrl+Delete** (na liście ostatnich) — usuń z historii

Ikona w zasobniku: lewy klik otwiera, prawy — menu z opcją **Uruchamiaj z Windows**.

## Budowanie

```powershell
dotnet build
dotnet run
# pojedynczy plik .exe:
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

Dane (historia, kursy, log) są w `%APPDATA%\Nova`.

## Licencja

MIT — zobacz [LICENSE](LICENSE).
