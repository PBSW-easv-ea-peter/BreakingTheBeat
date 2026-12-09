# Synopse-scope: SI og DBD

Fælles udgangspunkt for gruppen: hvad vi bygger, og hvad vi undersøger i hver synopse. Problemformuleringerne er **forslag** og skal omskrives med egne ord.

Undervisningskommentar: hver synopse skal begrænses til **2-3 undersøgelsespunkter**.

## Fælles kontekst

**Udgangspunkt:** `master` med PR #4 (QualityService) og #5 (api-gateway). PR #3 (Flyway) mangler merge. PR #7-#9 (yderligere udskillelser) er uden for synopsernes scope.

**Arkitektur efter ændringen:**
```
Gateway (monolit, MusicCatalog-modul, SQL)
  └─ OutboxMessage (samme transaktion som ændringen)
        └─► OutboxWorker ──► RabbitMQ ──► QualityService (MongoDB)
                                               └─► event retur til MusicCatalog (godkendt/afvist)
```

### Backend-flow
1. Et track eller en release ændres/indsendes i MusicCatalog. En outbox-række skrives i samme transaktion.
2. OutboxWorker læser outboxen og publicerer et event til RabbitMQ.
3. QC konsumerer eventet og opretter eller opdaterer dokumentet for det pågældende track eller den pågældende release.
4. Når en reviewer indsender et review, opdaterer QC dokumentet og tilføjer audit-poster (bruger, status, tidspunkt, kommentar pr. property).

### Frontend-flow
- **Oversigt:** QC-dokumenter med status *Awaiting QC*, *Ready for re-check* eller *Returned for fixes* vises i hver sin fane. Fra MusicCatalog: titel, artist, type, EAN. Fra QC: status, indsendt, seneste QC-note.
- **Review:** henter releasen/tracket og QC-dokumentet, markerer det, der ikke er godkendt eller er ændret siden sidste review, og viser den seneste kommentar. Revieweren godkender eller kommenterer og indsender.

### Dokumentmodel (besluttet)
Separate dokumenter for releases og tracks, fordi et track kan indgå i mange releases. Reviews og audit-poster indlejres i dokumentet.

## SI: Systemintegration

**Formål:** Udforske kommunikationen mellem services, når de trækkes ud af en monolit.

**Forslag til problemformulering:**
> Hvordan kan kommunikationen mellem en monolit og en udskilt service ændres fra synkron HTTP til asynkron, broker-baseret integration, og hvilke konsekvenser har det for robusthed og kobling?

**Undersøgelsespunkter (vælg 2-3):**
1. **Robusthed: synkron HTTP vs. broker.** Hvad sker der, når QC, RabbitMQ eller OutboxWorker er nede? Hvordan håndteres at-least-once-levering (idempotens, dubletter, rækkefølge)? *Forsøg:* stop containere under indsendelse, mål om events går tabt eller bliver behandlet to gange.
2. **Kontrakt og kobling.** Eventdesign: sender MusicCatalog et faktum ("release indsendt") eller en status til modtageren? Hvor meget data skal eventet bære (kun ID eller event-carried state transfer)? Hvordan versioneres kontrakten? I dag deler OutboxWorker kode med `Gateway`. *Forsøg:* ændr eventet og se, hvad der går i stykker.
3. **Sikkerhed mellem services** *(kandidat til at skære fra).* Service-identitet over for broker og services. `X-Worker-Key` valideres ikke i dag og giver en anden DB-rolle.

## DBD: Databaser

**Formål:** CQRS, hvor MusicCatalog (SQL) er skrivesiden og QC's MongoDB-dokumenter er en projektion, der opdateres fra events.

**Forslag til problemformulering:**
> Hvordan kan en dokumentbaseret læsemodel i MongoDB, opdateret asynkront fra en relationel skrivemodel, understøtte QC-flowet, og hvilke konsekvenser har det for konsistens og datamodellering?

**Undersøgelsespunkter (vælg 2-3):**
1. **Dokumentmodellering.** Separate dokumenter for releases og tracks (mange-til-mange), indlejring vs. reference, modellering efter adgangsmønstre. Sammenlign med QC's nuværende relationelle model på de samme forespørgsler.
2. **Eventual consistency.** Hvor længe er projektionen forældet efter en ændring i MusicCatalog? Hvad ser brugeren i mellemtiden? *Forsøg:* mål forsinkelsen fra commit i SQL til opdateret dokument.
3. **Genopbygning og dobbeltrolle** *(kandidat til at skære fra).* Kan projektionen genopbygges fra events? Dokumentet er både projektion og QC's egen skrivemodel (reviews), og den del kan ikke genopbygges fra MusicCatalog.

## Grænsen mellem SI og DBD

| Emne | SI | DBD |
|---|---|---|
| Eventet | Kontrakt, levering, kobling | Hvilke data projektionen får |
| Outbox | Leveringsgaranti mellem services | Atomicitet i samme transaktion (kun som forudsætning) |
| MongoDB | Kun som modtager | Datamodel, konsistens, forespørgsler |

Eventet er det fælles berøringspunkt. Beslutningen om, hvad eventet bærer, påvirker begge synopser.

## Åbne beslutninger
- Afhænger en release's QC-status af dens tracks' status?
- Hvem ejer QC-status: sender MusicCatalog et faktum, som QC selv omsætter til status?
- Returevent til MusicCatalog ved godkendelse eller afvisning: format og håndtering.
- "For specifik user": tildelt reviewer eller indsendende creator? Findes en tildelingsmodel?
- Hvilke felter bærer eventet (titel, artist, type, EAN eller kun ID)?
- Audit-log: gem bruger-ID og slå navnet op ved visning, ikke personnavne i dokumentet.
