// scripts/user-fixture.mjs
//
// Die Nutzer für Browser-Läufe (infrastructure-hndrc): Roman und Lena mit ihren festen Ids aus `src/Server/Users.fs` und
// der Gerätespeicher `bb-user` aus `src/Client/DeviceUser.fs`. Ohne gemerkten Nutzer steht mit geladener Liste
// „Wer bist du?“ vor jeder Seite.

export const ROMAN_ID = "b412cbb3-71d9-42f3-b056-27f65f6c3ca5";
export const LENA_ID = "3b47f286-bb2c-4168-9c40-9094c6c9392b";
export const DEVICE_USER_KEY = "bb-user";

export const MAX_ID = "7d0f6a3e-0000-4000-8000-0000000000aa";

export const user = (id, name) => ({ Id: { UserId: id }, Name: name });
export const USERS = [user(ROMAN_ID, "Roman"), user(LENA_ID, "Lena")];

/// Eine offene Rückfrage als `OpenQuestionView` (ledger-p2hd0): `by` fragt `asked`, beide aus `user(…)`.
export const openQuestion = (questionId, by, asked, askedAt = new Date().toISOString()) => ({
  QuestionId: questionId,
  AskedUserId: asked.Id,
  AskedUserName: asked.Name,
  AskedByUserId: by.Id,
  AskedByUserName: by.Name,
  AskedAt: askedAt,
});

/// Die Nachrichten eines Nutzers als `NotificationSettings` (ledger-g47hp), eingeschaltet mit dem erfundenen Thema der Skizze.
export const notifications = (over = {}) => ({ Configured: true, Enabled: true, Topic: "bb-beispiel-7f3kq9x2m4", Problem: null, ...over });

/// Die Zähler je Gefragtem einer Seite (`LedgerEntryPage.QuestionCounts`, eine Map als Liste von Paaren).
export const questionCounts = (entries) => {
  const counts = new Map();
  for (const { OpenQuestion } of entries) {
    if (OpenQuestion) counts.set(OpenQuestion.AskedUserId.UserId, (counts.get(OpenQuestion.AskedUserId.UserId) ?? 0) + 1);
  }
  return [...counts];
};

/// Merkt `id` vor dem Laden als Nutzer des Geräts. `target` ist Seite oder Kontext. Ein im Test gewählter Nutzer bleibt
/// beim Neuladen stehen.
export const rememberUser = (target, id = ROMAN_ID) =>
  target.addInitScript(
    ([key, value]) => {
      if (window.localStorage.getItem(key) === null) window.localStorage.setItem(key, value);
    },
    [DEVICE_USER_KEY, id],
  );

/// Mockt `getUsers` und merkt Roman auf dem Gerät. Die Karte „Nachrichten“ der Einstellungen ist aus.
export async function mockUsers(page, users = USERS) {
  await page.route("**/api/NotificationsApi/getNotificationSettings", (r) =>
    r.fulfill({ contentType: "application/json", body: JSON.stringify({ Ok: notifications({ Enabled: false, Topic: null }) }) }),
  );
  await page.route("**/api/UsersApi/getUsers", (r) =>
    r.fulfill({ contentType: "application/json", body: JSON.stringify({ Ok: users }) }),
  );
  await rememberUser(page);
}
