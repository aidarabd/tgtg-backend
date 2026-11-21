# Деплой на сервер (Hetzner + Docker Compose)

Что получится: один сервер, на нём три контейнера: **api** (ваш ASP.NET), **db** (PostgreSQL) и **caddy** (принимает запросы из интернета).
Порт базы наружу не открыт. Всё можно удалить и создать заново, ничего необратимого здесь нет.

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
Остальное можно оставить как есть: `SMS_PROVIDER=Console` значит, что коды пишутся в лог, а не отправляются.

## Шаг 8. Запуск

```bash
cd /opt/tgtg
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
docker compose -f deploy/docker-compose.prod.yml ps
```
Все три сервиса должны быть в статусе `running`. Проверка с вашего компьютера:
```bash
curl -i http://<IP-адрес>/
```
Проверка здоровья (приложение + база): `curl -i http://<IP-адрес>/health` должен вернуть **200 Healthy**.
Ответ **404** на `/` тоже нормален (адреса `/` в API нет). Ответ **502** значит, что Caddy жив, а api не запустился: смотрите логи ниже. Модуль входа уже работает: `POST http://<IP-адрес>/api/auth/otp/request` с телом `{"phone":"+996555123456"}`. При `SMS_PROVIDER=Console` код смотрите в логах api (`docker compose ... logs api`). Миграции базы применяются автоматически при старте.

Логи, если что-то не так:
```bash
docker compose -f deploy/docker-compose.prod.yml logs --tail=100 api
```

## Обновление после изменений в коде
Повторите шаг 6 (rsync) и шаг 8 (`up -d --build`). Данные базы сохраняются в Docker-томе `pgdata`.

## Бэкап базы
```bash
bash deploy/backup.sh      # создаёт файл в backups/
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
docker compose -f deploy/docker-compose.prod.yml exec -T db pg_restore -U toogoodtogo -d toogoodtogo --clean < backups/<файл>.dump
```
