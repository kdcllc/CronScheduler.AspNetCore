# Cron expressions (Cronos)

Six fields: second, minute, hour, day of month, month, day of week. With five fields the second is omitted.

| Field | Values | Special characters |
|---|---|---|
| Second (6-field only) | 0-59 | `* , - / H` |
| Minute | 0-59 | `* , - / H` |
| Hour | 0-23 | `* , - / H` |
| Day of month | 1-31 | `* , - / H L W ?` |
| Month | 1-12 or JAN-DEC | `* , - / H` |
| Day of week | 0-7 or SUN-SAT (0 and 7 are Sunday) | `* , - / H # L ?` |

| Syntax | Meaning | Example |
|---|---|---|
| `*` | every value | `* * * * *` every minute |
| `,` | list | `0 9,17 * * *` at 09:00 and 17:00 |
| `-` | range, may wrap | `0 23-2 * * *` hourly from 23:00 to 02:00 |
| `/` | step | `*/10 * * * * *` every 10 seconds |
| `L` | last | `0 0 L * *` last day of month; `0 0 * * 5L` last Friday |
| `L-n` | n days before the last | `0 0 L-1 * *` |
| `W` | nearest weekday | `0 0 15W * *`; `0 0 LW * *` last weekday |
| `#` | nth weekday of month | `0 0 * * MON#2` second Monday |
| `?` | no specific value (day fields) | `0 0 ? * MON` |
| `H` | jitter from the seed | `H H * * *` once a day |

All fields must match, so a restricted day of month and day of week both apply.

Macros: `@every_second`, `@every_minute`, `@hourly`, `@daily`, `@midnight`, `@weekly`, `@monthly`, `@yearly`, `@annually`.

`H` needs `CronJitterSeed`. The same expression and seed always give the same times.

## Examples

| Expression | Runs |
|---|---|
| `0 */5 * * * *` | every 5 minutes (6-field) |
| `30 2 * * *` | daily at 02:30 |
| `0 8 * * MON-FRI` | weekdays at 08:00 |
| `0 0 1 */3 *` | first day of every third month |

## Daylight saving time

Occurrences are computed in `CronTimeZone`. A time that is skipped when clocks move forward runs right after the jump. When clocks move back, interval expressions (with `*`, ranges or steps in the time fields) run in both repeated hours, and fixed times run once. Use `UTC` to avoid this.

Check an expression with `IScheduleEditor.Validate` or the MCP tool `validate_schedule`.
