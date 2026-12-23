# 0003: EventId til idempotens og Revision pr. release til rækkefølge

Status: Foreslået (2026-12-09, rettet 2026-12-13: `Version` → `Revision` efter PR #30/#33)

## Kontekst
Outboxen giver at-least-once levering: Dør workeren efter publish, men før rækken markeres som sendt, sendes eventet igen. Ved retry kan events også ankomme i forkert rækkefølge. Modtageren skal kunne skelne mellem:
- en **dublet** (samme event leveret to gange),
- en **ægte genindsendelse** (nyt event for samme release),
- et **forældet** event (ældre end det, modtageren allerede har behandlet).

Alternativer til rækkefølge:
- **Tidsstempel (`OccurredAtUtc`):** findes allerede, men ure på forskellige maskiner er ikke synkrone (clock skew), og to events kan få samme tidspunkt.
- **Tæller pr. release:** entydig og stiger altid.

Navnet `Version` blev droppet, fordi `Version` allerede er et domænefelt på releasen ("Radio edit").

## Beslutning
Hvert event bærer:
- `EventId` = outbox-rækkens id, sendt som `MessageId`. Til logning og tracing, og til idempotens hvor tilstanden alene ikke kan afgøre det.
- `Revision` pr. release. **Ejes af MusicCatalog** og stiger ved hver indsendelse, i samme transaktion som indsendelsen. Returevents fra QC bærer den revision, afgørelsen gælder, og tæller ikke selv op.

`OccurredAtUtc` sendes med til audit og visning, ikke til rækkefølge.

## Konsekvenser
- ✅ Dubletter og forældede events gør ingen skade (idempotent forbruger).
- ✅ Genindsendelse kan skelnes fra dublet, uden at kataloget ved noget om QC.
- ✅ Én tæller med én ejer. To tællere i hver sin database ville kun holde, så længe siderne skiftes til at handle.
- ⚠️ MusicCatalog skal have en `Revision`-kolonne pr. release (migration).
- ⚠️ `Revision` stiger kun ved indsendelse, og `ReleaseWithdrawn` bærer ingen revision. Et withdraw, der sættes i kø igen og ankommer efter en ny indsendelse, kan derfor ikke genkendes som forældet. Det kræver et sekvensnummer pr. release, der stiger ved hvert event (også withdraw), adskilt fra `Revision`.
- Hvordan returevents behandles, står i [0004](0004-qc-afgoerelse-er-endelig-pr-revision.md).
