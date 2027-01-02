## 6 late rejection of a finished release (H3)

100 releases per row. Numbers are releases where something changed.

| Release | Guards | Database | History changed | Status changed | Extra event | Refused by a constraint |
|---|---|---|---|---|---|---|
| Approved | Both | PostgreSQL | 0 | 0 | 0 | 0 |
| Approved | Both | MongoDB | 0 | 0 | 0 | 0 |
| Withdrawn | Both | PostgreSQL | 0 | 0 | 0 | 0 |
| Withdrawn | Both | MongoDB | 0 | 0 | 0 | 0 |
| Approved | EntryOnly | PostgreSQL | 0 | 100 | 100 | 0 |
| Approved | EntryOnly | MongoDB | 0 | 100 | 100 | 0 |
| Withdrawn | EntryOnly | PostgreSQL | 0 | 100 | 100 | 0 |
| Withdrawn | EntryOnly | MongoDB | 0 | 100 | 100 | 0 |
| Approved | None | PostgreSQL | 100 | 100 | 100 | 0 |
| Approved | None | MongoDB | 100 | 100 | 100 | 0 |
| Withdrawn | None | PostgreSQL | 0 | 0 | 0 | 100 |
| Withdrawn | None | MongoDB | 100 | 100 | 100 | 0 |

### MongoDB with validator

Generated releases that break the rules: 0 of 10000.

| Release | Guards | Database | History changed | Status changed | Extra event | Refused by the validator |
|---|---|---|---|---|---|---|
| Approved | None | MongoDB + validator | 100 | 100 | 100 | 0 |
| Withdrawn | None | MongoDB + validator | 0 | 0 | 0 | 100 |

| Write | Accepted |
|---|---|
| Normal approval | True |
| Normal rejection | True |
| New pending entry after the rejection | True |
| Rejection with a blank comment | False |
| Second pending entry | False |
| Same revision twice | False |
