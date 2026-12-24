# 0004: QC's afgørelse er endelig pr. revision

Status: Foreslået (2026-12-13)

## Kontekst
QC sender returevents (`ReleaseApproved`, `ReleaseReturnedForFixes`) til MusicCatalog. Begge bærer den revision, afgørelsen gælder (0003). Kunne QC sende flere afgørelser på samme revision (fx først "retur", så "godkendt" efter en fejl), ville MusicCatalog ikke kunne se, hvilken der er nyest, fordi de har samme revision og kan ankomme i vilkårlig rækkefølge.

Alternativer:
- **QC tæller også op** ved hver afgørelse: to tællere i to databaser, der kan kollidere, så snart begge sider kan handle samtidig (fx withdraw).
- **En sekvens pr. afgørelse i QC** ud over revision: virker, men løser et problem, domænet ikke har.
- **Én endelig afgørelse pr. revision.**

## Beslutning
QC's afgørelse er endelig for den indsendelse, den gælder. Er creatoren uenig, indsendes releasen igen med en ny revision. En godkendt release ændres kun via *takedown*, som er uden for scope. Fejlklik forebygges i brugerfladen (bekræftelse).

Returneret til rettelser sætter releasen tilbage til `Draft`: creatoren retter og indsender igen, hvilket giver en ny revision. En kladde, der har været indsendt (`Revision > 0`), sender stadig et event til QC, hvis den slettes. Det gør alle andre statusser også, så releases fra før `Revision`-kolonnen (revision 0) er dækket. I brugerfladen er en indsendt release låst, indtil den trækkes tilbage.

MusicCatalog bruger afgørelsen gennem aggregatet: `Release.ApplyQcDecision(revision, afgørelse)` accepterer kun, hvis releasen venter på QC (`ReadyForQc`/`InQc`) og `revision` er den aktuelle. Ellers er det en dublet eller en ældre revision → ack og log, ikke requeue.

### Samtidighed: optimistic concurrency
Med flere forbruger-replikaer giver "hent → kald metode → gem" risiko for *lost update*. `Release` får derfor et concurrency token (Postgres' `xmin`), så EF Core gemmer med `WHERE "Id" = … AND xmin = <læst værdi>`. Har en anden replika skrevet imellem, påvirkes 0 rækker, og EF kaster `DbUpdateConcurrencyException`. Forbrugeren lægger så beskeden tilbage i køen (se *Retry* nedenfor). Ved genleveringen hentes releasen på ny, og aggregatet afviser selv afgørelsen, fordi status allerede er afgjort.

Fravalgt:
- **Betinget UPDATE direkte i SQL** (`WHERE "Revision" = @rev AND "Status" IN (…)`): atomisk og kortere, men reglen ligger uden for aggregatet, så invarianterne kan omgås.
- **Pessimistisk lås** (`SELECT … FOR UPDATE`): virker, men holder en lås, mens handleren arbejder, og konflikter er sjældne her.

### Retry
Forbrugeren (`QualityControlEventConsumer`) bruger manuel ack (`autoAck: false`) og svarer RabbitMQ sådan:

| Udfald | Svar | Begrundelse |
|---|---|---|
| Afgørelsen anvendt | ack | |
| Afvist af aggregatet (dublet eller ældre revision) | ack + log | Korrekt adfærd. Requeue ville sende beskeden i ring. |
| Ukendt release | ack + log (warning) | Bliver ikke bedre af at prøve igen. |
| Ukendt routing key eller ugyldig payload | nack uden requeue → `gateway.quality-control.dlq` | Fejlen er i beskeden, ikke i forbrugeren. Den ligger klar til fejlsøgning. |
| `DbUpdateConcurrencyException` | nack med requeue, straks | Konflikten er løst, når beskeden kommer igen: aggregatet ser den nye status. |
| Anden fejl (fx databasen nede) | vent 5 s, nack med requeue | Forbigående fejl. Pausen forhindrer, at beskeden kører i ring med fuld fart. Efter loftet går beskeden til DLQ (se nedenfor). |
| Servicen lukker ned | nack med requeue | En anden replika eller næste opstart tager den. |

**Loft for retries (#40):** køen er en quorum queue med `x-delivery-limit = 5`. Efter første levering plus 5 genleveringer (ca. 30 s med 5 s pause) dead-letter'er RabbitMQ selv beskeden til DLQ med `x-first-death-reason = delivery_limit`. Forbrugeren ændres ikke. Prisen: er databasen nede længere end loftet, havner afgørelserne i DLQ i stedet for at vente. De er ikke tabt, men skal flyttes tilbage manuelt (shovel eller management-UI'et). Uden loft ville en fejl, der *ikke* er forbigående (fx en bug i handleren), gå i ring hvert 5. sekund for altid. En genleveret besked kommer stadig forrest i køen, så den bremser andre beskeder, men nu kun i begrænset tid.

## Konsekvenser
- ✅ Invarianterne bliver i `Release` (DDD), som i resten af MusicCatalog.
- ✅ Ingen ProcessedEvents-tabel i MusicCatalog: status + revision afgør, om afgørelsen er brugt.
- ✅ Ingen *lost update* mellem forbruger-replikaer.
- ⚠️ Konflikter og forbigående fejl løses med requeue, højst 5 gange. Derefter DLQ og manuel genafspilning (se *Retry*).
- ⚠️ QC skal selv sikre, at der kun sendes én afgørelse pr. revision.
- ⚠️ `xmin` gælder alle skrivninger til `Release`, også HTTP-handlerne (`UpdateReleaseHandler`, `WithdrawReleaseHandler`). En konflikt dér giver `DbUpdateConcurrencyException`, som `ExceptionHandlingMiddleware` mapper til 409 Conflict.
- ✅ En release kan ikke redigeres fra indsendelse (`ReadyForQc`) til afgørelse, så QC afgør altid præcis det indhold, der hører til revisionen.
