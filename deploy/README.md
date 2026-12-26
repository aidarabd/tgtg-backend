# Деплой на сервер (Hetzner + Docker Compose)

Что получится: один сервер, на нём **PostgreSQL** (установлен прямо на сервер, не в Docker) и два контейнера: **api** (ваш ASP.NET) и **caddy** (принимает запросы из интернета).
Порт базы наружу не открыт: к ней подключаются только сам сервер (`localhost:5432`) и контейнеры Docker. Всё можно удалить и создать заново, ничего необратимого здесь нет.

## Шаг 1. Ключ для входа на сервер (на вашем компьютере, один раз)

```bash
ssh-keygen -t ed25519 -C "tooGoodToGo"
cat ~/.ssh/id_ed25519.pub
```
Вторая команда печатает **публичный** ключ (одна строка, начинается с `ssh-ed25519`). Его можно показывать. Файл `id_ed25519` без `.pub` это приватный ключ, он остаётся только у вас.

## Шаг 2. Создание сервера на Hetzner

1. Зарегистрируйтесь на hetzner.com, перейдите в Cloud Console и создайте проект.
2. **Add Server**:
   - Location: Nuremberg или Helsinki
   - Image: **Ubuntu 24.04**
   - Type: **CPX22** (2 vCPU, 4 ГБ, ~16.99 €/мес; на 21.11.2026 более дешёвые CX23/CX33 на сайте Hetzner помечены «not available», если появятся в наличии, берите CX33 или CX23)
   - SSH keys: вставьте публичный ключ из шага 1
   - Backups: **включить**
   - Name: `tgtg-beta`
3. Нажмите **Create & Buy now**. Через минуту появится IP-адрес сервера (например `203.0.113.10`).

## Шаг 3. Первый вход и защита сервера

```bash
ssh root@<IP-адрес>
```
Дальше команды выполняются уже на сервере:

```bash
apt update && apt upgrade -y
apt install -y ufw
ufw allow OpenSSH && ufw allow 80 && ufw allow 443
ufw --force enable
```
Эти правила пускают только SSH, HTTP и HTTPS. Всё остальное закрыто.

## Шаг 4. Установка Docker

```bash
curl -fsSL https://get.docker.com | sh
docker --version && docker compose version
```

## Шаг 5. Проверка, что сервер вообще доступен (без вашего кода)

```bash
docker run -d --name hello -p 80:80 nginx
```
Откройте в браузере `http://<IP-адрес>`: должна появиться страница «Welcome to nginx».
Если появилась, значит, сервер, порты и Docker работают. Убираем тест:
```bash
docker rm -f hello
```

## Шаг 6. Загрузка проекта на сервер

На **вашем компьютере**, из папки `tooGoodToGo`:
```bash
rsync -avz --exclude bin --exclude obj --exclude .idea --exclude backups backend/ root@<IP-адрес>:/opt/tgtg/
```

## Шаг 7. Настройка секретов (на сервере)

```bash
cd /opt/tgtg
cp deploy/.env.example deploy/.env
```
Сгенерируйте три секрета и вставьте их в `deploy/.env` (редактор `nano deploy/.env`):
```bash
openssl rand -hex 24   # DB_PASSWORD
openssl rand -hex 32   # JWT_SECRET
openssl rand -hex 24   # OTP_SECRET
```
Остальное можно оставить как есть. Пустой `SMS_PROVIDER` выбирается по `APP_ENVIRONMENT`: в `Production` это `Console` (коды пишутся в лог, а не отправляются), в `Staging` - `Mock`.
Для тестового сервера достаточно `APP_ENVIRONMENT=Staging`: SMS не отправляются, а подходит код из `SMS_MOCK_CODE` (по умолчанию `123456`). В `Production` режим `Mock` запрещён: приложение не запустится.

### Установка PostgreSQL (на сервере)
```bash
apt-get update && apt-get install -y postgresql
cd /tmp
PW=$(grep -E '^DB_PASSWORD=' /opt/tgtg/deploy/.env | cut -d= -f2-)
sudo -u postgres psql -v pw="$PW" <<< "CREATE ROLE toogoodtogo LOGIN PASSWORD :'pw';"
sudo -u postgres createdb -O toogoodtogo toogoodtogo
```
Разрешите подключение из контейнеров Docker (сеть `172.16.0.0/12`), но не из интернета
(`18` замените на установленную версию, см. `pg_lsclusters`):
```bash
echo "listen_addresses = '*'" > /etc/postgresql/18/main/conf.d/tgtg.conf
echo "host toogoodtogo toogoodtogo 172.16.0.0/12 scram-sha-256  # tgtg-docker" >> /etc/postgresql/18/main/pg_hba.conf
ufw allow from 172.16.0.0/12 to any port 5432 proto tcp comment 'postgres from docker'
systemctl restart postgresql
```
Порт 5432 из интернета остаётся закрытым (ufw его не разрешает). Подключиться к базе на сервере: `sudo -u postgres psql toogoodtogo`
или `psql -h localhost -U toogoodtogo toogoodtogo`. С вашего компьютера (DataGrip и т. п.) используйте SSH-туннель к серверу и `localhost:5432`.

## Шаг 8. Запуск

```bash
cd /opt/tgtg
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
docker compose -f deploy/docker-compose.prod.yml ps
```
Оба сервиса (`api`, `caddy`) должны быть в статусе `running`. Проверка с вашего компьютера:
```bash
curl -i http://<IP-адрес>/
```
Проверка здоровья (приложение + база): `curl -i http://<IP-адрес>/health` должен вернуть **200 Healthy**.
Ответ **404** на `/` тоже нормален (адреса `/` в API нет). Ответ **502** значит, что Caddy жив, а api не запустился: смотрите логи ниже. Модуль входа уже работает: `POST http://<IP-адрес>/api/auth/otp/request` с телом `{"phone":"+996555123456"}`. В режиме `Console` код смотрите в логах api (`docker compose ... logs api`). Миграции базы применяются автоматически при старте.

Логи, если что-то не так:
```bash
docker compose -f deploy/docker-compose.prod.yml logs --tail=100 api
```

## Обновление после изменений в коде
Обычно вручную ничего делать не нужно: push в ветку `staging` разворачивается автоматически (см. «CI/CD» ниже).
Вручную: повторите шаг 6 (rsync) и шаг 8 (`up -d --build`). Данные базы хранятся в PostgreSQL на сервере (`/var/lib/postgresql`), Docker их не трогает.
Миграции базы применяет само приложение при старте (`Database__MigrateOnStartup: "true"` в `docker-compose.prod.yml`).

## CI/CD (GitHub Actions)
- `.github/workflows/ci.yml` — на каждый push в `staging`/`main` и каждый pull request: сборка, тесты, проверка, что после изменения моделей не забыта миграция (`dotnet ef migrations has-pending-model-changes`).
- `.github/workflows/deploy.yml` — после успешного CI для push в `staging` (или вручную: Actions → Deploy staging → Run workflow) подключается к серверу по SSH и запускает `/usr/local/bin/tgtg-deploy <commit>` (копия — `deploy/tgtg-deploy.sh`): обновляет `/opt/tgtg` до проверенного коммита, пересобирает контейнеры, ждёт статус healthy. Затем workflow проверяет `/health`.
- Деплой не запустится, если в `/opt/tgtg` на сервере есть локальные изменения (`git status`) — правки делаются через git, а не на сервере.

Настройка (один раз):
1. Отдельный ключ для GitHub Actions: `ssh-keygen -t ed25519 -N "" -C github-actions-deploy@tgtg-backend -f tgtg_deploy_key`.
2. На сервере скрипт: `install -m 755 deploy/tgtg-deploy.sh /usr/local/bin/tgtg-deploy`, а в `/root/.ssh/authorized_keys` — публичный ключ с ограничением, чтобы он мог запускать только этот скрипт:
   `command="/usr/local/bin/tgtg-deploy",no-pty,no-port-forwarding,no-agent-forwarding,no-X11-forwarding ssh-ed25519 AAAA... github-actions-deploy@tgtg-backend`
3. В GitHub: Settings → Secrets and variables → Actions → New repository secret:
   - `DEPLOY_SSH_KEY` — содержимое приватного ключа `tgtg_deploy_key` целиком;
   - `DEPLOY_KNOWN_HOSTS` — вывод `ssh-keyscan -t ed25519 <IP-адрес>` (сверьте отпечаток с `ssh-keygen -F <IP-адрес> -l` на своём компьютере).
4. После добавления секретов удалите приватный ключ со своего компьютера.

## Бэкап базы
```bash
bash deploy/backup.sh      # создаёт файл в backups/ (запускать от root)
```
Чтобы запускалось само каждый день в 03:00:
```bash
(crontab -l 2>/dev/null; echo "0 3 * * * cd /opt/tgtg && bash deploy/backup.sh") | crontab -
```
Копию стоит периодически скачивать к себе: `scp root@<IP>:/opt/tgtg/backups/*.dump .`

## Когда появится домен
1. Купите домен, в DNS создайте запись `A`: `api.<ваш-домен>` → IP сервера.
2. В `deploy/.env` поставьте `SITE_ADDRESS=api.<ваш-домен>`.
3. `docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d`. Caddy сам получит бесплатный сертификат HTTPS.

## Если хочется «всё с нуля»
В консоли Hetzner удалите сервер и создайте новый. Бэкап базы позволит восстановиться:
```bash
sudo -u postgres pg_restore -d toogoodtogo --clean --if-exists < backups/<файл>.dump
```
