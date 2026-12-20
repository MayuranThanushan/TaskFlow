# SaaS-047: API keys and signed webhooks

Implemented and verified locally on 20 December 2026. API flags `Integrations:Enabled` and `Integrations:WebhookDeliveryEnabled`, browser flag `VITE_INTEGRATIONS_ENABLED`. Off by default in production. Owners and Admins manage both on the API & webhooks page and confirm with their password.

## API keys

Send `Authorization: Bearer tfk_...` to `/api/v2/workspaces/{companyId}/` followed by `projects`, `tasks`, `work`, `dashboard` or `activity`.

- A key acts as the person who created it and can never do more than that person can do now. If they leave, it stops working.
- Read keys cannot write. No key can change membership or ownership, or reach accounts, policy, plans or other keys.
- Keys last 1 to 365 days. The full key is shown once and only its hash is stored.

## Webhooks

TaskFlow sends a POST for each project change. The body has IDs only, never titles or comments, so fetch details with an API key:

```json
{"id":"…","type":"Project.TaskCreated","schemaVersion":1,"occurredAtUtc":"2026-12-20T09:00:00Z","companyId":"1","projectId":"1","taskId":"2"}
```

**Check the signature** before trusting the body. `TaskFlow-Signature` looks like `t=1766221200,v1=<hex>`:

```js
import { createHmac, timingSafeEqual } from 'node:crypto'
// rawBody must be the exact bytes received, before JSON parsing.
export function isFromTaskFlow(secret, header, rawBody) {
  const { t, v1 } = Object.fromEntries(header.split(',').map(part => part.split('=')))
  if (!t || !v1 || Math.abs(Date.now() / 1000 - Number(t)) > 300) return false
  const expected = createHmac('sha256', secret).update(t + '.').update(rawBody).digest()
  const received = Buffer.from(v1, 'hex')
  return received.length === expected.length && timingSafeEqual(received, expected)
}
```

- Answer with any 2xx status within 10 seconds. Other answers are retried after 30 seconds, 2, 8 and 32 minutes. After five failed events in a row the webhook turns off.
- The same event can arrive twice. Use `TaskFlow-Event-Id` to ignore repeats.
- Addresses must be public https. Private and internal networks are refused when saving and again when sending, and redirects are not followed.
- Events from a private project are sent only while the webhook's creator can open that project.

Delivery is tested with a controlled receiver, not with a third-party service. Secrets use the Data Protection key ring, so keep that ring private, backed up and shared by every API instance.

[Current documentation index](../documentation-index.md)
