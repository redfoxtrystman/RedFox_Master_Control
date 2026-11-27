# Alpha53n inventory performance

Base: alpha53m stability-features (a9f038e31708716c5c2a339cd1b903cf0c4e183e).

## Changes
- All seven inventory mutation handlers retain their authoritative server response.
- Mark cache entries stale without globally refetching them; refresh only the pending action query immediately.
- Preserve existing action history, undo, explicit Save, save reload and provenance.
- Slow full inventory state construction (>=250 ms) emits a timing diagnostic without logging item or trainer data.

## Validation
The rebuild runs a guarded patch self-test before applying the overlay, then uses the existing frontend/backend compilation and regression checks. The patch fails closed if the seven expected mutation sites do not match. Windows UI latency has not been measured. Full inventory state reconstruction remains a potential bottleneck; do not replace it with a cross-request cache without proving undo/reload consistency.
