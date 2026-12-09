# 0003: EventId til idempotens og Version pr. release til rækkefølge

Status: Foreslået (2026-12-09)

## Kontekst
Outboxen giver at-least-once levering: Dør workeren efter publish, men før rækken markeres som sendt, sendes eventet igen. Ved retry kan events også ankomme i forkert rækkefølge. QC skal kunne skelne mellem:
- en **dublet** (samme event leveret to gange),
- en **ægte genindsendelse** (nyt event for samme release),
- et **forældet** event (ældre end det, QC allerede har behandlet).

Alternativer til rækkefølge:
- **Tidsstempel (`OccurredAtUtc`):** findes allerede, men ure på forskellige maskiner er ikke synkrone (clock skew), og to events kan få samme tidspunkt.
- **Versionsnummer pr. release:** en tæller, som øges i samme transaktion som ændringen. Den er entydig og stiger altid.

## Beslutning
Hvert event bærer:
- `EventId` = `OutboxMessage.Id`. QC gemmer behandlede id'er i ProcessedEvents i samme transaktion som opdateringen. Kendt id → ack og ignorér.
- `Version` pr. release. Er versionen ≤ den senest gemte for releasen → ack og ignorér.

`OccurredAtUtc` og `ActorUserId` sendes med til audit og visning, ikke til rækkefølge.

## Konsekvenser
- ✅ Dubletter og forældede events gør ingen skade (idempotent forbruger).
- ✅ Genindsendelse kan skelnes fra dublet, uden at kataloget ved noget om QC.
- ⚠️ MusicCatalog skal have en versionskolonne pr. release, som øges ved hver indsendelse.
- ⚠️ ProcessedEvents vokser og skal ryddes op på sigt (fx efter X dage).
- ⚠️ Kræver, at opdatering og ProcessedEvents gemmes i samme transaktion. I MongoDB kræver det et replica set.
