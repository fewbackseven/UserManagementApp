# UserManagementApp

## API authentication

The app connects to `https://harshuhere.dev/` (configured in `Services/ApiConfiguration.cs`).
Login and registration fetch the API public key and encrypt the password with RSA-OAEP/SHA-256;
the Base64 ciphertext is sent in the API's `password` field. HTTPS is required.

The API returns an access token and expiry in JSON and sets the refresh token as a secure,
HttpOnly cookie. The app stores the access-token session and refresh-cookie value in MAUI
`SecureStorage`, refreshes the session when needed, and does not use SQLite for credentials.
Registration validation follows the API contract: password length 12–128 and username length
3–50 using letters, digits, periods, underscores, and hyphens.

## Shared locations map

The public Locations tab is available before sign-in. It reads map markers from
`GET /api/locations` using the visible map bounds. Admin controls are shown only when the
authenticated `GET /whoami` response includes the `Admin` role; the API remains authoritative
for create, update, and archive authorization.

Android uses the .NET MAUI native map control backed by Google Maps. Supply a Google Maps SDK
for Android key as the `GoogleMapsApiKey` MSBuild property, for example:

```powershell
dotnet build -f net8.0-android -p:GoogleMapsApiKey=YOUR_RESTRICTED_KEY
```

The key is embedded in the Android app package, so restrict it to this app's Android package
and signing certificate and enable only the required Maps SDK. No device-location permission
is requested. Apple targets use the same platform-neutral API and native MAUI map control but
haven't been validated yet. Windows map rendering is deferred while the app targets .NET 8.