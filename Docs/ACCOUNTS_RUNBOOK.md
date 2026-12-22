# Loqzen accounts: runbook

Loqzen's own accounts live in our database (ASP.NET Core Identity) and answer under `api/auth`. The phone
app uses them. Until the web does too, the older logins keep working next to them. A password chosen in the new login also works on
installed phone apps. One chosen in an older app stays in that app.

## Settings

All in the server's `.env`.

| Setting | Needed | What for |
|---|---|---|
| `JWT_SECRET_KEY` | Yes | Signs sessions. At least 32 characters, different on every server: `openssl rand -base64 48` |
| `APP_BASE_URL` | Yes | Address of the web. Every link in an email starts with it |
| `SMTP_*` | Yes | Without email nobody can confirm an address, accept an invitation or reset a password |
| `JWT_SECRET_KEY_PREVIOUS` | Only when changing the key | The key before the current one |
| `TRUSTED_PROXIES` | Recommended behind a proxy | Addresses or ranges of our proxies. Without it, limits per address are off; the lock per account always works |

## Giving accounts to the people who already sign in

The migration only adds tables. Accounts are created by a command, and it can run as many times as needed: it adds what
is missing.

1. Back up the database.
2. Start the new version once, so the migration runs.
3. Look first. This writes nothing:

       docker compose exec api dotnet ShiftWork.Api.dll accounts preview

4. Read the "To review by hand" list and fix those records:
   - **two records with this email**: two employees, or two users, of one company share an email. Correct one.
   - **employee and user with nothing joining them**: the employee record and the login have the same email, and nobody
     confirmed they are the same person. If they are, send that employee an invitation.
   - **already has an account: send an invitation**: they joined another company after the first run.
5. Create them:

       docker compose exec api dotnet ShiftWork.Api.dll accounts create

What the counts mean:

- **Keep their password**: they use the password of the phone app.
- **Must create one from an email**: the first time they try to sign in with the new login they get the link. They are
  the people who only used the web, and those who work for several companies.
- **Completed**: an employee record or a login added later in a company they already belong to.
- **Without access, no account**: employees who only use the kiosk. Invite them when they need the phone.

## Releasing the phone app that uses accounts

The new app only knows the new login: whoever has no account can't sign in again. Keep this order.

1. Deploy the API and the web together. The links in the emails open pages of the web.
2. Run `accounts preview`, fix the "To review by hand" list and run `accounts create`.
3. Send yourself an invitation or a password reset and open the link on a phone. It must open the page in the language
   of the phone.
4. Publish the new app. Phones that are signed in stay in with the session they have, at most 30 days, and then sign in
   with the same email and password.
5. Seven days later run `accounts create` again. It gives an account to people who accepted an older invitation meanwhile.

Until step 5, somebody who joined with an older invitation and can't sign in to the new app needs `accounts create`.

## Changing the signing key without signing people out

1. Copy the current `JWT_SECRET_KEY` to `JWT_SECRET_KEY_PREVIOUS` and write a new `JWT_SECRET_KEY`.
2. Restart the API.
3. After 30 days empty `JWT_SECRET_KEY_PREVIOUS` and restart.

If the key leaked, leave `JWT_SECRET_KEY_PREVIOUS` empty. Phones and web renew by themselves on the new login; the older
logins sign in again.

## When someone cannot get in

| What happens | What to do |
|---|---|
| "Try again in a few minutes" | Five wrong tries lock the account 5 minutes, then 10, 20, 40 and at most 60. Resetting the password unlocks it |
| No email arrives | Check `SMTP_*` and the log. Emails are tried again after 1, 5 and 30 minutes, and a restart loses the waiting ones: ask for a new link. For 10 minutes a second request sends nothing: the first link still works |
| Link does not work | Reset: 30 minutes. Confirming the email or creating a password: 24 hours. Invitation: 7 days. A new link cancels the one before it |
| Lost the phone with the codes | One of the ten recovery codes works once each. Without them there is no way in through the app: confirm who they are and turn the second step off in the database |
| Signed out by itself, with an email about it | A copy of the session was used. Reset the password |

Turning the second step off by hand, only after confirming the person's identity:

    UPDATE Accounts SET TwoFactorEnabled = 0, ConcurrencyStamp = NEWID() WHERE NormalizedEmail = 'ANA@EXAMPLE.COM';
    DELETE t FROM AccountAuthenticators t JOIN Accounts a ON a.Id = t.UserId WHERE a.NormalizedEmail = 'ANA@EXAMPLE.COM';

Sign-in history is in `SignInEvents` for 90 days: `ok`, `wrong_password`, `wrong_code`, `locked`, `unknown`, `no_password`,
`sign_up_again`.

## Going back

The older version runs with the new tables in place, so going back is starting the older image. Accounts, sessions and
invitations stay in the database for the next try. Passwords chosen in the new login keep working on phones.
