# Workshop OS 2.0.7 — Counter Keys

Owner/admin can configure provider keys and manage repair services from Settings.

## Integrations

- **SMS:** save Generic HTTP or Twilio keys on the server (URL, from/sender, Account SID, API key). Keys are masked when read back. Leave blank to keep an existing key.
- **IMEI lookup:** save a GET API URL + key. Use `?imei=` or `{imei}` in the path. New ticket **Lookup** fills make/model when the provider returns them.
- Without SMS keys, messages stay simulated (same as before). Env vars `SMS_*` / `IMEI_*` still work as fallbacks.

## Services & prices

- Settings lists repair services with labour $ and minutes.
- Add / edit / delete services (device model, repair type, part grade, labour, minutes).
- Save shop markup, default labour, GST, and diagnostic fee from the WinUI Settings page.

## API

- `GET/PUT /api/settings/integrations/sms`
- `PUT /api/settings/integrations/imei`
- `POST /api/imei/lookup`
- `DELETE /api/presets/:id`
