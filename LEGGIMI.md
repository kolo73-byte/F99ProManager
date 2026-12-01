# F99 Pro Manager

App Windows non ufficiale per configurare la tastiera **EPOMAKER x AULA F99 Pro**.

## Come avviarla

1. Fai doppio clic su **build.bat**. Usa il compilatore C# già incluso in Windows (.NET Framework 4), quindi non devi installare nulla.
2. Si crea **F99ProManager.exe** nella stessa cartella: avvialo.
3. Collega la tastiera **con il cavo USB**, che serve per tasti, colori per tasto e macro, e chiudi il driver ufficiale AULA, se è aperto.

Se la compilazione non riesce, invia a Claude il contenuto di `build.log`.

## Funzioni

| Scheda | Cosa fa |
|---|---|
| Dispositivo | Connessione, modello, batteria, tempo di standby. Esce da sola dalla "modalità firmware" in cui entra la manopola se la tieni premuta (bug noto: il volume smette di funzionare). |
| Illuminazione | I 18 effetti integrati con luminosità (0–9), velocità (0–4) e colore. Colori per singolo tasto dipinti col mouse. |
| Tasti | Rimappatura su 4 livelli (Base, Fn, Fn 2, Tap): tasti e combinazioni, tasti multimediali, mouse, macro, funzioni della tastiera, disattivazione. |
| Macro | Registrazione dalla tastiera con i tempi reali o con un'attesa fissa, modifica dei tempi, salvataggio nella memoria della tastiera. |
| Test tasti | Mostra in tempo reale i tasti premuti, quelli ancora da provare, la manopola e i possibili doppi input. È utile dopo aver cambiato gli switch. |
| Profili e backup | Esporta e importa tutta la configurazione in un file `.f99` e ripristina la configurazione originale. |

## Sicurezza

- L'app non modifica mai il firmware. Lavora solo sulla configurazione.
- Prima di ogni scrittura salva un backup in `%APPDATA%\F99ProManager\backup`.
- Dopo ogni scrittura rilegge la tastiera. Se i dati non coincidono, rimette la versione precedente.
- Alla prima connessione via cavo salva `originale.f99`, cioè la configurazione di fabbrica (o quella che avevi) da cui puoi sempre ripartire.
- In 2.4 GHz il firmware accetta solo letture e il cambio di effetto. In Bluetooth la configurazione non è disponibile.

## Crediti

AULA non ha pubblicato il protocollo: è stato ricostruito dalla community. Questa app si basa sul lavoro open source
[aula-f99-pro-hub](https://github.com/xx12ek/aula-f99-pro-hub) (licenza MIT): `docs/PROTOCOL.md`, `core/aula.py`, `core/macro.py`, `core/keymap.json`.
Alcuni dettagli non sono confermati e nell'app sono segnati come sperimentali: il significato dei modi delle macro e il livello "Tap".
