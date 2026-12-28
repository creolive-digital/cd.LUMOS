# Reminders

Reminders deliver in-app notifications to the owner at a specified time. They are stored durably in `Lumos.Persistence` via the `Reminder` entity and have no capability side effects of their own.

## Reminder entity

| Field | Type | Description |
|---|---|---|
| `Id` | Guid | Primary key. |
| `Title` | string | Notification title shown to the owner. |
| `Body` | string? | Optional descriptive body. Max 2000 characters. |
| `FireAtUtc` | DateTimeOffset | UTC time the reminder fires (authoritative). |
| `TimeZoneId` | string | Owner-specified time zone for display. UTC is authoritative. |
| `RecurrenceRule` | string? | Null = one-time. Same format as `ScheduledTask.RecurrenceRule`. |
| `NextFireAtUtc` | DateTimeOffset? | UTC time of the next fire for recurring reminders. Updated after each delivery. |
| `IsActive` | bool | Completed one-time reminders are deactivated; recurring reminders remain active. Default `true`. |
| `LastDeliveredAtUtc` | DateTimeOffset? | UTC time of the last delivery. |
| `DeliveryCount` | int | Total number of deliveries (idempotency and missed-run tracking). |
| `CreatedAtUtc` | DateTimeOffset | UTC creation timestamp. |
| `UpdatedAtUtc` | DateTimeOffset | UTC last-modified timestamp. |
| `IsDeleted` | bool | Soft delete flag. |

## Recurrence rules

Same format as the scheduler engine (`docs/SCHEDULER_ENGINE.md`): `null` (one-time), `"daily"`, `"weekly:MON,WED"`, `"hourly:N"`.

After a one-time reminder fires, `IsActive` is set to `false`. After a recurring reminder fires, `NextFireAtUtc` is advanced and `LastDeliveredAtUtc` is updated.

## Delivery model

Reminders are checked and delivered by the Cloud's reminder service. Delivery is in-app only (SignalR push to the connected browser session). No email, SMS, or external notification channels are used.

A reminder is considered delivered when the in-app notification is dispatched. If the owner is not connected at fire time, the missed reminder is recorded in `DeliveryCount` and `LastDeliveredAtUtc`; it is not retried after the missed window (missed reminders are not queued for later delivery by default).

## Security constraints

- Reminder `Title` and `Body` are owner-supplied display text. They are not passed to Gemini or any AI model.
- Reminders cannot trigger capability execution. They are notification-only records.
- Reminders are soft-deleted; deleted reminders are excluded from listing and delivery but remain in the database for audit purposes.
