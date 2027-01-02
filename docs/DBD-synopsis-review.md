# Review: bring DBD-synopsis.md in line with the requirements and SYS-synopsis.md

## Context

`docs/DBD-synopsis.md` is still draft B: it has a draft status block, "(forslag)" in headings, notes to the group and a gap in the reference numbers. It is also too long. The body (everything before the references) is about 1,580 words, against about 1,010 in SYS, and the limit is 2–3 pages. Hand-in is 4 January 2027. The goal is a text ready to hand in, with the same structure and tone as SYS. No measurements change.

I checked the numbers against `experiments/dbd/results/` in commit `f2da592`, and the code claims against `2862705`. The figures in the result tables match.

## Progress

We take one section at a time.

- [x] Header
- [x] 1. Indledning og motivation
- [x] 2. Problemformulering ("audit-tabel" changed to "append-only historiktabel" to match the experiment)
- [x] 3. Metode og valg (trigger-based audit table kept in the text; cites reference numbers from the new list)
- [x] 4. Analyse og resultater (result tables moved to bilag F; trigger sentence marked as untested)
- [x] 5. Konklusion (show Peter: expectations from the earlier draft removed)
- [x] Referencer (Write Concern dropped, not cited)
- [x] Bilag (the header already points to bilag B)
- [x] Move the group notes to `DBD-synopsis-noter.md`
- [x] Verification

## Files

- `docs/DBD-synopsis.md`: rewritten in Danish
- `docs/DBD-synopsis-noter.md`: new. The learning-goals table and group notes move here unchanged, since they are useful for exam prep but don't belong in the hand-in

SYS, the template, the guideline and the code are not touched. Nothing is committed.

## New structure (same as SYS)

| Section | Content |
|---|---|
| Header | Title `# Synopsis: …`, group/course/hand-in line, and a repository line with commit links: `2862705` (QC in MongoDB) and `f2da592` (experiment, not merged to master). Status block removed |
| 1. Indledning og motivation | Shortened: DMG/BreakingTheBeat context, the field-by-field review, why history matters, flat table → document |
| 2. Problemformulering | Question without "(forslag)" or the quote block, and with "append-only historiktabel" instead of "audit-tabel". Scope shortened |
| 3. Metode og valg | The current sections 3 and 4 merged. Theory shortened to what the analysis uses: access patterns/embedding, atomicity, append-only vs. audit table, derived values. Then A1/A3/A6, the experiment setup and H1–H3. Alternatives point to bilag E |
| 4. Analyse og resultater | Key numbers in prose, then one bold paragraph per hypothesis, "Prisen", "Afvejninger" and "Forbehold", as in SYS. The three result tables move to bilag F |
| 5. Konklusion | Rewritten, see below |
| Referencer | Renumbered 1–4 without the gap, in SYS's list format. Citations in the text updated |
| Bilag | A document model, B how to run the experiment, C relational schema, D raw results, E choices and alternatives (table), F results (tables) |

Target: a body of at most about 1,050 words, with the main argument readable without the appendix.

## Content fixes

1. **The conclusion contradicts H1.** It says "vi forventede … hurtigere opslag", but H1 predicted equal speed. It also lists track reuse as an expectation, which is not a hypothesis. Both are removed, and the conclusion answers the problem statement directly.
2. **"Rapporten tager under et sekund" is only true for the median** (743 ms). p95 is 1,060 ms. Becomes "ca. 0,7 sek. (median)".
3. **The experiment doesn't run QualityService itself.** It uses the same document shape and updates in a separate program. The method section will say so.
4. The reference to "Patricks emneforslag 13" is removed, because it is not a source.

Proposed conclusion:

> Dokumentmodellen giver enkelhed: et review er ét dokument og én atomisk skrivning, hvor PostgreSQL kræver tre skrivninger i en transaktion. Den giver hverken bedre svartid eller bedre dataintegritet. Med index er køen og historikken lige hurtige i de to databaser, og i begge afhænger beskyttelsen af afgørelserne af betingelserne i vores egen opdatering. Prisen er spørgsmål på tværs af releases, som var ca. 22 gange langsommere ved 100.000 releases, og en afledt status, der skal holdes i sync. H1 og H2 holder, mens H3 kun holder for historikken.
>
> Vi beholder MongoDB, fordi QC reviewer én release ad gangen, og det er den arbejdsgang, dokumentet er formet efter. PostgreSQL ville have været et lige så gyldigt valg. Usikkert er, om enkelheden holder med tracks, hvor et review rammer flere dokumenter.

## For the group to check

- The old status block says the group must approve the problem statement and conclusion. I remove the block, but the approval is still yours to get.
- The text mentions an audit table with a trigger from W37, but the reference list has no W37 source. I will keep the mention as "(DBD W37)" and not invent a title.

## Verification

- Compare every number in the new text with `git show f2da592:experiments/dbd/results/results.md` and `overwrite.md`.
- Count the words before "Referencer" and compare with SYS.
- Check that every `[n]` has a reference and every reference is used, that every bilag is mentioned in the text, and that the linked paths exist in the linked commits.
- Search for leftovers: "udkast", "forslag", "Claude", "Noter til gruppen".
- Go through the "Before handing in" list in `docs/synopsis_template.md`.
