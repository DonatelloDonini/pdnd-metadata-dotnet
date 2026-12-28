<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo-dark.svg">
    <img src="assets/logo.svg" alt="Pdnd.Metadata" width="96">
  </picture>
</p>

<h1 align="center">Pdnd.Metadata</h1>

<p align="center">
  Estrazione dei metadati delle richieste PDND per servizi .NET.
</p>

<p align="center">
  <a href="https://www.nuget.org/packages/Pdnd.Metadata"><img alt="NuGet" src="https://img.shields.io/nuget/v/Pdnd.Metadata?style=flat-square"></a>
  <a href="https://www.nuget.org/packages/Pdnd.Metadata"><img alt="Download" src="https://img.shields.io/nuget/dt/Pdnd.Metadata?style=flat-square"></a>
  <a href="https://github.com/italia/pdnd-metadata-dotnet/actions/workflows/ci.yml"><img alt="CI" src="https://img.shields.io/github/actions/workflow/status/italia/pdnd-metadata-dotnet/ci.yml?branch=main&label=CI&style=flat-square"></a>
  <a href="https://github.com/italia/pdnd-metadata-dotnet/actions/workflows/codeql.yml"><img alt="CodeQL" src="https://img.shields.io/github/actions/workflow/status/italia/pdnd-metadata-dotnet/codeql.yml?branch=main&label=CodeQL&style=flat-square"></a>
  <a href="https://scorecard.dev/viewer/?uri=github.com/italia/pdnd-metadata-dotnet"><img alt="OpenSSF Scorecard" src="https://img.shields.io/ossf-scorecard/github.com/italia/pdnd-metadata-dotnet?label=OpenSSF%20Scorecard&style=flat-square"></a>
  <a href="https://opensource.org/licenses/MIT"><img alt="Licenza MIT" src="https://img.shields.io/badge/License-MIT-yellow.svg?style=flat-square"></a>
</p>

<p align="center">
  <b>Italiano</b> · <a href="README.EN.md">English</a>
</p>

---

Ogni richiesta che arriva a un e-service pubblicato sulla PDND contiene un voucher e, spesso, anche
una tracking evidence, una prova DPoP, il digest del corpo e una firma di integrità. Per sapere chi
sta chiamando e per quale finalità, e per ritrovare quella chiamata nei log, bisogna leggere e
decodificare tutti questi header.

Pdnd.Metadata lo fa al posto tuo e raccoglie il risultato in uno snapshot con chiavi dai nomi
stabili. I nomi sono definiti in una specifica separata: così due servizi della stessa
amministrazione registrano la stessa informazione allo stesso modo.

## In breve

```csharp
var md = accessor.Current;

md.GetFirstValue(PdndMetadataKeys.PdndVoucherConsumerId);   // "69e2865e-..." ente fruitore
md.GetFirstValue(PdndMetadataKeys.PdndVoucherPurposeId);    // "1b361d49-..." finalità
md.GetFirstValue(PdndMetadataKeys.PdndVoucherEserviceId);   // "b8c6d7ad-..." e-service
md.GetFirstValue(PdndMetadataKeys.CorrelationId);           // "b7c1..."
```

## Indice

- [Dove si colloca](#dove-si-colloca)
- [Cosa fa e cosa non fa](#cosa-fa-e-cosa-non-fa)
- [Pacchetti](#pacchetti)
- [Utilizzo](#utilizzo)
- [Configurazione](#configurazione)
- [Metadati estratti](#metadati-estratti)
- [Sicurezza](#sicurezza)
- [Prestazioni e robustezza](#prestazioni-e-robustezza)
- [Osservabilità](#osservabilità)
- [Specifica e vettori di conformità](#specifica-e-vettori-di-conformità)
- [Compatibilità](#compatibilità)
- [Riferimenti normativi](#riferimenti-normativi)
- [Documentazione ufficiale PDND](#documentazione-ufficiale-pdnd)
- [Contribuire](#contribuire)
- [Supporto e segnalazioni](#supporto-e-segnalazioni)
- [Licenza](#licenza)

## Dove si colloca

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/diagrams/architecture-dark.svg">
    <img src="assets/diagrams/architecture.svg" alt="Collocazione architetturale">
  </picture>
</p>

Il middleware lavora all'interno del servizio erogatore, dopo il reverse proxy e l'autenticazione e
prima dell'autorizzazione. Si limita a leggere: non decide se fidarsi del chiamante e non rifiuta
mai una richiesta.

## Cosa fa e cosa non fa

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/diagrams/pipeline-dark.svg">
    <img src="assets/diagrams/pipeline.svg" alt="Pipeline di estrazione">
  </picture>
</p>

La libreria legge e normalizza i dati, ma non ne verifica l'autenticità.

| Cosa fa | Cosa non fa |
| --- | --- |
| Decodifica il voucher (`Bearer` e `DPoP`), la tracking evidence e la prova DPoP | Non verifica le firme JWS |
| Riporta il `cnf.jkt` del voucher e l'`ath` della prova | Non verifica che la prova DPoP corrisponda al voucher |
| Normalizza `Digest` e `Content-Digest` | Non confronta il digest con il corpo ricevuto |
| Legge i claim di `Agid-JWT-Signature` | Non controlla che gli header firmati corrispondano a quelli ricevuti |
| Riporta gli identificativi di correlazione e tracing | Non riconosce token scaduti o riutilizzati |
| Limita la quantità di dati conservati | Non autorizza e non nega l'accesso |

La validazione di voucher e token spetta ad altri componenti: l'autenticazione dell'applicazione, un
gateway o un middleware dedicato. Da sola, questa libreria non offre alcuna garanzia di sicurezza.

## Pacchetti

| Pacchetto | Contenuto |
| --- | --- |
| `Pdnd.Metadata` | Estrazione dei metadati, indipendente dal framework web |
| `Pdnd.Metadata.AspNetCore` | Middleware, registrazione dei servizi, accessor e binding per controller e Minimal API |
| `Pdnd.Metadata.Diagnostics` | Tag sulle tracce e metriche, utilizzabili con OpenTelemetry |

Tutti e tre supportano `net8.0` e `net10.0`.

```bash
dotnet add package Pdnd.Metadata.AspNetCore
```

## Utilizzo

### Registrazione dei servizi

Per prima cosa si registrano i servizi. Le impostazioni predefinite vanno bene nella maggior parte
dei casi: vengono conservati solo gli header della allow list, che comprende già quelli di tracing e
correlazione, `Forwarded` e `X-Forwarded-For`. Basta aggiungere quelli che servono in più.

```csharp
builder.Services.AddPdndMetadata(options =>
{
    options.HeaderAllowList.Add("X-Ente-Richiedente");   // un header applicativo da conservare

    options.PathExclusions.Add("/health");
    options.PathExclusions.Add("/metrics");
});
```

### Middleware

Poi si aggiunge il middleware, prima degli endpoint. Attenzione all'ordine in due casi:

- deve stare dopo `UseAuthentication()`, altrimenti le chiavi `claim.*` restano vuote;
- se prima del middleware c'è `UseForwardedHeaders()`, l'indirizzo del client passa da
  `X-Forwarded-For` a `net.remote_ip`, e in `net.forwarded_for` trovi solo gli eventuali indirizzi
  rimasti.

```csharp
app.UseAuthentication();
app.UsePdndMetadata();
app.UseAuthorization();
```

### Lettura dei metadati

In un controller i metadati si leggono tramite l'accessor:

```csharp
[HttpGet("/resource")]
public IActionResult Get([FromServices] IPdndMetadataAccessor accessor)
{
    var md = accessor.Current;

    return Ok(new
    {
        consumer = md?.GetFirstValue(PdndMetadataKeys.PdndVoucherConsumerId),
        purpose = md?.GetFirstValue(PdndMetadataKeys.PdndVoucherPurposeId)
    });
}
```

In una Minimal API basta dichiarare un parametro:

```csharp
app.MapGet("/resource", (PdndCallerMetadataParameter pdnd) =>
{
    var md = pdnd.Value;

    return Results.Ok(new
    {
        purpose = md.GetFirstValue(PdndMetadataKeys.PdndVoucherPurposeId),
        dpopMethod = md.GetFirstValue(PdndMetadataKeys.PdndDpopHtm)
    });
});
```

Per avere tutti i metadati insieme c'è `Snapshot()`. Ogni chiamata crea una copia completa, quindi
conviene chiamarlo una volta sola e riutilizzare il risultato.

Un'applicazione completa, con richieste pronte da inviare, si trova in
[`samples/Pdnd.Metadata.SampleApi`](samples/Pdnd.Metadata.SampleApi).

## Configurazione

Le opzioni si impostano con `AddPdndMetadata()`, come nell'esempio [qui sopra](#registrazione-dei-servizi).

### Header e percorsi

| Opzione | Predefinito | Effetto |
| --- | --- | --- |
| `CaptureAllHeaders` | `false` | Conserva tutti gli header, tranne quelli della deny list |
| `HeaderAllowList` | insieme minimo | Header conservati quando `CaptureAllHeaders` è disattivato |
| `HeaderDenyList` | credenziali note | Header che non vengono mai conservati |
| `PathExclusions` | vuoto | Percorsi esclusi dall'estrazione. Il confronto è per segmenti interi: `/health` non esclude `/healthcare` |

### Limiti

| Opzione | Predefinito | Effetto |
| --- | --- | --- |
| `MaxHeaderCount` | `64` | Numero massimo di header conservati |
| `MaxHeaderValuesPerName` | `10` | Numero massimo di valori per lo stesso header |
| `MaxValueLength` | `2048` | Lunghezza massima di un valore; i valori più lunghi vengono troncati |
| `MaxTokenLength` | `16384` | Lunghezza massima di un token; quelli più lunghi vengono ignorati |

### Dati conservati

| Opzione | Predefinito | Effetto |
| --- | --- | --- |
| `CapturePath` | `true` | Registra `http.path` e `pdnd.dpop.htu`; da disattivare se il path contiene dati personali |
| `CaptureQueryString` | `true` | Registra `http.query`; da disattivare se la query string contiene dati personali |
| `CaptureRawTrackingEvidenceHeader`, `CaptureRawDpopHeader`, `CaptureRawSignatureHeader` | `false` | Conservano i token firmati originali; sconsigliate in produzione |
| `CaptureRawDigestHeader` | `true` | Conserva `Digest` e `Content-Digest` originali, che non sono credenziali |

### Decodifiche

| Opzione | Predefinito | Effetto |
| --- | --- | --- |
| `Parse*`, `PromoteTracingHeaders`, `NormalizeForwardedHeaders` | `true` | Attivano le singole decodifiche, indipendenti l'una dall'altra |

### Diagnostica

Le opzioni di `Pdnd.Metadata.Diagnostics` si impostano con `AddPdndDiagnostics()`.

| Opzione | Predefinito | Effetto |
| --- | --- | --- |
| `IncludeConsumerDimensions` | `true` | Suddivide il contatore per ente fruitore, finalità e client |
| `MaxDistinctValuesPerDimension` | `100` | Numero massimo di valori diversi per dimensione; gli altri finiscono sotto `other` |

## Metadati estratti

Le chiavi sono raggruppate per prefisso:

| Prefisso | Origine |
| --- | --- |
| `http.*`, `net.*` | Metodo, schema, host, path, query string, indirizzi, porte e catena dei proxy |
| `security.*` | HTTPS, mTLS (solo l'impronta del certificato), protocollo TLS e HTTP |
| `claim.*` | Claim dell'utente autenticato, dopo `UseAuthentication()` |
| `trace.*`, `correlation.id` | W3C Trace Context e identificativi di richiesta |
| `pdnd.voucher.*` | Claim del voucher: `client_id`, `purposeId`, `consumerId`, `producerId`, `eserviceId`, `descriptorId`, `cnf.jkt`, `digest`; per gli scambi asincroni anche `interactionId`, `scope`, `urlCallback` |
| `pdnd.trackingEvidence.*` | Claim di `Agid-JWT-TrackingEvidence`, compresi i dati di audit `userID`, `userLocation`, `LoA` |
| `pdnd.dpop.*` | Prova DPoP, compresi `htm`, `htu` e `ath` |
| `pdnd.digest.*`, `pdnd.content_digest.*` | Digest del corpo, nel formato legacy e in quello RFC 9530 |
| `pdnd.signature.*` | Claim di `Agid-JWT-Signature`, compresi gli header firmati |
| `http.header.*` | Valore originale degli header ammessi dalla configurazione |
| `metadata.truncated` | Presente quando alcuni header sono stati scartati perché oltre il limite `MaxHeaderCount` |

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/diagrams/keyspace-dark.svg">
    <img src="assets/diagrams/keyspace.svg" alt="Namespace delle chiavi canoniche">
  </picture>
</p>

L'elenco completo, con il claim di origine di ogni chiave, è in
[`spec/PDND_METADATA_SCHEMA.md`](spec/PDND_METADATA_SCHEMA.md).

I nomi dei claim sono quelli usati negli esempi del manuale operativo PDND. Due avvertenze:

- l'ente fruitore si ricava da `consumerId`. La chiave `pdnd.voucher.organizationId` resta per i
  token che contengono ancora quel claim, ma i voucher attuali non lo prevedono;
- l'header della tracking evidence è `Agid-JWT-TrackingEvidence`. La variante
  `Agid-JWT-Tracking-Evidence` è accettata solo per compatibilità.

## Sicurezza

La libreria tratta dati delicati, perciò segue tre regole.

**L'header `Authorization` non viene mai salvato.** Il voucher viene decodificato per leggerne i
claim, ma il token non finisce in nessuna chiave.

**Si conservano solo gli header della allow list.** `CaptureAllHeaders` è disattivato, perché salvare
tutti gli header vorrebbe dire salvare anche credenziali con nomi che la libreria non può conoscere.
Se lo attivi, la deny list continua comunque a escludere `Authorization`, `Proxy-Authorization`,
`Cookie`, `X-Api-Key` e altri nomi comuni.

**I token firmati non si conservano.** Di tracking evidence, prova DPoP e `Agid-JWT-Signature`
restano solo i claim. Il token originale viene salvato solo se lo chiedi con le opzioni
`CaptureRaw*`.

Un header assente, malformato o troppo grande viene semplicemente ignorato: un errore di lettura non
fa mai fallire la richiesta.

Infine, `Forwarded` e `X-Forwarded-For` sono attendibili solo se li imposta un reverse proxy o un
gateway di cui ti fidi. Altrimenti il chiamante può scriverci ciò che vuole, quindi non usarli per
identificarlo.

### Dati personali nell'URL

L'URL di una richiesta può contenere dati personali. Succede, per esempio, negli e-service di PA e
gestori di servizi pubblici che riguardano persone iscritte in ANPR o AIRE: secondo
l'[Allegato 7 delle Linee guida PDND](https://www.agid.gov.it/sites/agid/files/2026-11/Linee_guida_PDND_v2_allegato_7.pdf),
devono ricevere l'ID ANPR nel path o nella query string.

La libreria registra path e query string in `http.path` e `http.query`; l'URL compare anche nel claim
`htu` della prova DPoP. Se nel tuo caso contengono dati personali, puoi escluderli dallo snapshot:

```csharp
builder.Services.AddPdndMetadata(o =>
{
    o.CapturePath = false;        // http.path e pdnd.dpop.htu
    o.CaptureQueryString = false; // http.query
});
```

Le opzioni valgono solo per lo snapshot. ASP.NET Core può scrivere l'URL anche nei propri log e nelle
tracce, che vanno configurati a parte. Ricorda inoltre che sono dati personali anche i claim di audit
`pdnd.trackingEvidence.userID` e `pdnd.trackingEvidence.userLocation`.

## Prestazioni e robustezza

La libreria lavora su ogni richiesta, quindi deve essere leggera e non deve mai causare problemi
all'applicazione che la usa.

- **Non blocca.** Lavora interamente in memoria: niente accessi a disco, chiamate di rete o attese.
  L'estrattore non ha stato condiviso e può servire più richieste contemporaneamente.
- **Non fa fallire le richieste.** Se l'estrazione va in errore, la configurazione non è valida o un
  logger o un exporter di metriche smette di funzionare, la richiesta prosegue comunque, nel
  peggiore dei casi con uno snapshot vuoto. Se dimentichi `AddPdndMetadata()`, vengono usate le impostazioni
  predefinite e nel log compare un avviso. Le eccezioni dei tuoi endpoint non vengono toccate.
- **Costa poco.** Per una richiesta PDND completa di voucher, prova DPoP, tracking evidence, firma e
  digest servono poche decine di microsecondi e poche decine di KB di memoria. `MaxValueLength`,
  `MaxTokenLength` e `MaxHeaderCount` impediscono che il costo cresca senza controllo.
- **Resiste agli input malevoli.** I token troppo lunghi vengono ignorati senza decodificarli e
  scartarne uno malformato richiede al massimo qualche decina di microsecondi.
- **Si può escludere dove non serve.** `PathExclusions` salta l'estrazione per percorsi come health
  check e metriche, e ogni decodifica si può disattivare singolarmente.

## Osservabilità

`Pdnd.Metadata.Diagnostics` aggiunge i principali metadati PDND alle tracce e conta le richieste per
fruitore. Usa `Activity` e `Meter`, che fanno parte di .NET: funziona con OpenTelemetry senza
dipendere dai suoi pacchetti.

I tag vengono aggiunti all'`Activity` che ASP.NET Core crea per ogni richiesta. Per vederli nelle
tracce basta quindi attivare la strumentazione ASP.NET Core di OpenTelemetry; non serve
`AddSource(PdndInstrumentation.ActivitySourceName)`.

```bash
dotnet add package Pdnd.Metadata.Diagnostics
```

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(t => t.AddAspNetCoreInstrumentation())
    .WithMetrics(m => m.AddMeter(PdndInstrumentation.MeterName));

app.UsePdndMetadata();
app.UsePdndDiagnostics();
```

Il contatore `pdnd.requests` suddivide le richieste per ente fruitore (`consumerId`, oppure
`organizationId` nei token meno recenti), finalità (`purposeId`) e client (`client_id`). Gli
identificativi che cambiano a ogni richiesta, come `jti`, compaiono solo nelle tracce.

Questi valori arrivano da un voucher non ancora verificato, quindi il chiamante può inventarli. Per
evitare che le metriche crescano senza limite, ogni dimensione accetta al massimo
`MaxDistinctValuesPerDimension` valori diversi (`100` se non specificato) e raggruppa gli altri sotto
`other`.

C'è un'avvertenza: il limite si riempie con i primi valori ricevuti e si azzera solo al riavvio. Chi
inviasse molti identificativi falsi subito dopo l'avvio farebbe quindi finire i fruitori reali sotto
`other`. Se i voucher non vengono validati prima di arrivare al servizio, per esempio da un gateway,
valuta se alzare il limite o disattivare le dimensioni.

```csharp
builder.Services.AddPdndDiagnostics(o =>
{
    o.MaxDistinctValuesPerDimension = 500;
    // o.IncludeConsumerDimensions = false;
});
```

## Specifica e vettori di conformità

La cartella [`spec/`](spec/) contiene la definizione delle chiavi e una serie di vettori di
conformità: esempi di header in ingresso, ciascuno con le chiavi che ci si aspetta di ottenere e
quelle che non devono comparire. Il formato non dipende dal linguaggio, quindi puoi usarli per
verificare anche un'altra implementazione.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/diagrams/conformance-dark.svg">
    <img src="assets/diagrams/conformance.svg" alt="Modello di conformità">
  </picture>
</p>

I vettori vengono eseguiti dai test di questa libreria e da una seconda implementazione in Python,
scritta partendo dalla sola specifica. Non è pensata per essere usata: serve a verificare che la
specifica sia completa e non lasci dubbi.

Il gruppo più utile è `adversarial`, che raccoglie i casi in cui è facile sbagliare: token con
quattro segmenti, caratteri Base64 al posto di Base64Url, sequenze UTF-8 non valide e token con
`alg: none`.

## Compatibilità

**Dalla 1.x alla 2.0.0.** Ci sono due modifiche non compatibili: `CaptureAllHeaders` ora è
disattivato per impostazione predefinita, e il metodo `Snapshot()` sostituisce la proprietà
`Items`, che resta disponibile come obsoleta fino alla 3.0.0.

**Dalla 2.0.0 alla 2.1.0.** Nel contatore `pdnd.requests` l'ente fruitore è indicato da
`pdnd.voucher.consumerId` invece che da `pdnd.voucher.organizationId`, un claim che i voucher
attuali non contengono. Se hai dashboard basate sul vecchio nome, vanno aggiornate.

**Dalla 2.1.0 alla 2.2.0.** Nessuna modifica incompatibile alle API e valori predefiniti invariati. Se il payload di un
token non è leggibile, non vengono più prodotte nemmeno le chiavi ricavate dal suo header, come
`pdnd.voucher.alg`.

Tutti i dettagli sono nel [changelog](CHANGELOG.md).

## Riferimenti normativi

La libreria tiene conto delle norme e delle specifiche in vigore al **28 dicembre 2026**, data
dell'ultima verifica.

| Riferimento | Versione considerata | Cosa riguarda nella libreria |
| --- | --- | --- |
| [Linee guida interoperabilità tecnica, Pattern di sicurezza](https://www.agid.gov.it/sites/agid/files/2024-07/Linee_guida_interoperabilit%C3%A0PA_All2_Pattern_sicurezza.pdf) | 1.1, Determinazione AgID 128 del 23 maggio 2023 | `Agid-JWT-Signature`, `Digest` e tracking evidence (`INTEGRITY_REST_01/02`, `AUDIT_REST_01/02`) |
| [Linee guida sull'infrastruttura PDND](https://www.agid.gov.it/sites/agid/files/2025-06/Linee_guida_Infrastruttura_Interoperabilit%C3%A0_PDND_v2_maggio_2025.pdf) | 2.0, Determinazione AgID 98 del 19 giugno 2025 | Voucher e scambi asincroni con callback |
| [Linee guida PDND, Allegato 7](https://www.agid.gov.it/sites/agid/files/2026-11/Linee_guida_PDND_v2_allegato_7.pdf) | Determinazione AgID 176 del 23 novembre 2026 | ID ANPR nell'URL: opzioni `CapturePath` e `CaptureQueryString` |
| [PDND Interoperabilità](https://developer.pagopa.it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/v1.0/altre-informazioni/changelog/changelog-2026) | 2.25.0 del 2 dicembre 2026 | Claim dei voucher Bearer, DPoP e degli scambi asincroni |

La tabella indica solo quali versioni sono state esaminate: usare la libreria non rende di per sé
un servizio conforme. Se noti un aggiornamento non ancora considerato, apri una issue.

## Documentazione ufficiale PDND

- [Guide PDND Interoperabilità](https://developer.pagopa.it/pdnd-interoperabilita/guides)
- [Utilizzo dei voucher](https://developer.pagopa.it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/riferimenti-tecnici/utilizzare-i-voucher)
- [Approfondimento su DPoP](https://developer.pagopa.it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/riferimenti-tecnici/utilizzare-i-voucher/approfondimento-su-dpop)
- [Verificare un voucher DPoP (erogatore)](https://developer.pagopa.it/it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/v1.0/tutorial/tutorial-per-lerogatore/come-verificare-la-validita-di-un-voucher-dpop)
- [Voucher con informazioni aggiuntive (AUDIT_REST_02)](https://developer.pagopa.it/it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/v1.0/tutorial/tutorial-per-il-fruitore/come-richiedere-un-voucher-bearer-per-le-api-di-un-erogatore-con-informazioni-aggiuntive)
- [Scambi di dati asincroni](https://developer.pagopa.it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/v1.0/riferimenti-tecnici/e-service/scambi-di-dati-asincroni)
- [Manuale operativo tracing](https://developer.pagopa.it/pdnd-interoperabilita/guides/manuale-operativo-tracing)
- [Linee Guida AgID sull'interoperabilità tecnica](https://www.agid.gov.it/it/argomenti/interoperabilita)

## Contribuire

I contributi sono benvenuti. Crea un fork e un branch a partire da `develop`, poi apri una pull
request verso `develop`. I messaggi di commit seguono le
[Conventional Commits](https://www.conventionalcommits.org/). Prima di inviare le modifiche, esegui
i test:

```bash
dotnet test --solution Pdnd.Metadata.slnx
```

Il contributo più utile è un nuovo vettore di conformità. Se in un'integrazione reale hai incontrato
un token con una struttura non ancora prevista, proponilo sostituendo i valori con dati fittizi. Vale
anche, anzi soprattutto, se la libreria lo gestisce male. Per il resto vedi
[CONTRIBUTING.md](CONTRIBUTING.md).

## Supporto e segnalazioni

- **Bug e proposte:** apri una [issue](https://github.com/italia/pdnd-metadata-dotnet/issues).
- **Vulnerabilità:** segui la [security policy](SECURITY.md), senza aprire issue pubbliche.
- **Altre informazioni:** francesco.delre[at]protonmail.com.

## Autore

| [![Francesco Del Re](https://github.com/engineering87.png?size=100)](https://github.com/engineering87) |
| ------------------------------------------------------------------------------------------------------ |
| **Francesco Del Re** |
| Autore e maintainer |

## Licenza

Distribuito con licenza MIT. Vedi [LICENSE](LICENSE).
