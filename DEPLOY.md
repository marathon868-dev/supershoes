# Деплой SuperShoes на Render

Приложение подготовлено к запуску в Docker на Render:
порт берётся из `PORT`, строка подключения — из `ConnectionStrings__Default`
или `DATABASE_URL`, схема и демо-данные создаются автоматически при первом старте.

## Что добавлено

| Файл | Назначение |
|---|---|
| `Dockerfile` | multi-stage сборка .NET 10 → runtime-образ |
| `.dockerignore` | исключает `bin`, `obj`, `node_modules`, `.git`, документацию |
| `render.yaml` | Blueprint: web-сервис + PostgreSQL + переменные окружения |
| `Program.cs` | чтение `PORT`, разбор `DATABASE_URL`, `X-Forwarded-*`, `/healthz`, ретраи подключения к БД |
| `SuperShoes.csproj` | CSV из `import/` копируются в publish (нужны для автосида) |

---

## Вариант 1. Blueprint (рекомендуется)

1. Запушьте репозиторий на GitHub (ветка `main`).
2. Откройте [dashboard.render.com](https://dashboard.render.com) → **New** → **Blueprint**.
3. Подключите GitHub и выберите репозиторий `supershoes`.
4. Render прочитает `render.yaml` и создаст:
   - PostgreSQL `supershoes-db` (база `supershoes`, пользователь `supershoes`);
   - web-сервис `supershoes` (Docker, free);
   - переменные `ASPNETCORE_ENVIRONMENT=Production` и
     `ConnectionStrings__Default` (автоматически из базы).
5. Нажмите **Apply** и дождитесь окончания сборки.
6. Откройте URL вида `https://supershoes-xxxx.onrender.com`.

При первом старте в логах появится:

```
Импорт завершён: 22 товаров, 4 пользователей, 10 заказов
Now listening on: http://0.0.0.0:10000
```

---

## Вариант 2. Вручную

### 1. База данных

1. **New** → **PostgreSQL** → план **Free** → создайте базу.
2. Откройте базу → **Connections** → скопируйте **Internal Database URL**
   (для сервисов Render) или **External Database URL** (для доступа с ПК).

### 2. Web-сервис

1. **New** → **Web Service** → подключите репозиторий.
2. Настройки:
   - **Language / Runtime:** Docker;
   - **Branch:** `main`;
   - **Dockerfile Path:** `./Dockerfile`;
   - **Instance Type:** Free;
   - **Health Check Path:** `/healthz`.
3. Environment Variables:

| Ключ | Значение |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__Default` | Internal Database URL из Render |
| `DATABASE_URL` *(альтернатива)* | тот же URL, если удобнее |

Достаточно одной из двух переменных подключения. Поддерживаются оба формата:
`postgres://user:pass@host:5432/db` и обычная строка Npgsql
`Host=...;Port=5432;Database=...;Username=...;Password=...`.

4. **Create Web Service**.

---

## Проверка после деплоя

- `GET https://<ваш-сервис>.onrender.com/healthz` → `ok`.
- Главная страница открывается, товары и фото загружаются.
- Вход `admin` → доступна панель `/Admin`.
- Вход `anna` → корзина и оформление заказа работают.

Если база пустая, приложение само создаёт схему (`EnsureCreated`) и импортирует
`import/*.csv`. Повторный импорт не выполняется, если таблица `roles` уже заполнена.

---

## Локальная проверка Docker (если установлен Docker)

```powershell
docker build -t supershoes .

docker run --rm -p 8080:8080 `
  -e PORT=8080 `
  -e ASPNETCORE_ENVIRONMENT=Production `
  -e "ConnectionStrings__Default=Host=host.docker.internal;Port=5432;Database=supershoes;Username=postgres;Password=postgres" `
  supershoes
```

Откройте `http://localhost:8080`.

Проверка без Docker:

```powershell
dotnet publish -c Release -o .\publish
$env:PORT="5199"
$env:DATABASE_URL="postgres://postgres:postgres@127.0.0.1:5432/supershoes"
dotnet .\publish\SuperShoes.dll
```

---

## Если в логах `Failed to connect to 127.0.0.1:5432`

Это значит, что web-сервис не получил строку подключения и использует локальный
`appsettings.json`. Исправление:

1. Откройте в Render созданную PostgreSQL-базу → **Connect** →
   скопируйте **Internal Database URL**.
2. Откройте web-сервис → **Environment** → **Add Environment Variable**:
   - ключ: `ConnectionStrings__Default`
   - значение: Internal Database URL;
   - либо ключ `DATABASE_URL` с тем же значением.
3. **Save Changes** → дождитесь redeploy (или нажмите **Manual Deploy**).
4. В логах должно появиться `Now listening on: http://0.0.0.0:...`, а затем
   `Импорт завершён: 22 товаров...`.

Если база и сервис находятся в разных регионах, Internal URL не сработает —
создайте базу в том же регионе или используйте **External Database URL**.

---

## Важные нюансы

- **Free-инстанс засыпает** после простоя. Первый запрос после сна может идти
  30–60 секунд — это нормально.
- **Free PostgreSQL у Render** имеет ограничение по сроку жизни (обычно 30 дней).
  Для долгой демонстрации проверьте актуальные условия Render или используйте
  платный план / внешнюю PostgreSQL.
- **CSS.** `wwwroot/css/app.css` уже собран и лежит в репозитории. Если меняли
  Razor-разметку или классы Tailwind, перед пушем выполните:
  ```powershell
  npm run css:build
  ```
  В Docker Node.js не используется — образ собирается быстрее.
- **Безопасность.** По условию задания вход выполняется только по логину, без
  пароля. Это значит, что любой, кто знает адрес сайта и логин `admin`, получит
  полный доступ. Публичная ссылка Render — учебная демонстрация; не размещайте
  её в открытых источниках и не храните в этой базе реальные персональные данные.
- **Сброс демо-данных.** Подключитесь к базе через External URL и выполните
  `DROP SCHEMA public CASCADE; CREATE SCHEMA public;`, затем перезапустите
  web-сервис — данные импортируются заново.
- **Секреты.** Пароль PostgreSQL не хранится в репозитории: Render передаёт его
  через переменную окружения. Локальный `appsettings.json` используется только
  для разработки.
