# 0001: Events er faktum, ikke kommandoer

Status: Foreslået (2026-12-09)

## Kontekst
MusicCatalog og QualityService (QC) kommunikerer asynkront via outbox og RabbitMQ. I dag hedder eventet `ReleaseSubmittedToQc`, og navnet peger på modtageren. Spørgsmålet er, om MusicCatalog skal fortælle, hvad der er sket (et faktum), eller fortælle QC, hvad den skal gøre (en kommando/status).

QC har sine egne statusser (*Awaiting QC*, *Ready for re-check*, *Returned for fixes*). Ved genindsendelse efter en afvisning skal releasen vises under *Ready for re-check*.

Alternativer:
- **Kommando/status:** MusicCatalog sender fx `SetQcStatus(AwaitingQC)` eller `ReleaseResubmittedForRecheck`. MusicCatalog skal så kende QC's statusser og regler.
- **Faktum:** MusicCatalog sender `ReleaseSubmitted`, uanset om det er første gang eller en genindsendelse. QC afgør selv betydningen ud fra sin egen historik.

## Beslutning
Events beskriver, hvad der er sket hos afsenderen, i datid og uden modtageren i navnet: `ReleaseSubmitted`, `ReleaseWithdrawn`. QC ejer sine statusser. Har QC allerede et dokument for releasen med status *Returned for fixes*, bliver en ny `ReleaseSubmitted` til *Ready for re-check*.

Kilde: Newman, *Building Microservices* (2. udg.), kap. 4: "An event is a fact – a statement that something happened" (s. 110) og "With a request, we are asking a microservice to do something" (s. 112).

## Konsekvenser
- ✅ Løsere kobling: Nye statusser eller regler i QC kræver ingen ændring i MusicCatalog.
- ✅ Andre kan lytte på samme event uden ændringer hos afsenderen (fx DBD's read-model).
- ✅ Ét event til både første indsendelse og genindsendelse.
- ⚠️ QC skal kende sin egen historik pr. release for at tolke eventet.
- ⚠️ `ReleaseSubmittedToQcDto` og typen i outboxen skal omdøbes.
