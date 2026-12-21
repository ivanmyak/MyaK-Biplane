# Локальный домен `ivan-pc.biplane` для домашней сети

Цель: чтобы любое устройство в домашней сети открывало клиент по адресу
`http://ivan-pc.biplane`, а не по `http://192.168.x.x:5081`.

## 1. Почему `pc_name:порт` не работал

- Отладочный профиль `dotnet run` слушал `http://localhost:5049` — только петлю.
- В `docker-compose.debug.yml` клиент проброшен как `${CLIENT_PORT:-5081}:80`,
  то есть правильный порт — **5081**, а не 80 и не 5049.
- ASP.NET Core в Development дополнительно фильтрует `Host` и пускает только
  `localhost`, поэтому даже при привязке к `0.0.0.0` имя хоста могло дать 400.
- Мобильные браузеры почти не умеют разрешать Windows NetBIOS-имена (`ivan-pc`),
  поэтому надёжнее цифровой IP или собственный DNS.

## 2. Быстрый старт по IP

```powershell
powershell -ExecutionPolicy Bypass -File scripts/run-dev-lan.ps1
```

Скрипт поднимает сервер комнат на `5179` и клиент на `0.0.0.0:5049`, разрешает любые `Host`
и печатает DHCP-IP. На телефоне: `http://192.168.3.36:5049`. Если не идёт — разрешите порты:

```powershell
New-NetFirewallRule -DisplayName 'MyaK dev' -Direction Inbound -LocalPort 5049,5179 -Protocol TCP -Action Allow
```

Если клиент и сервер запущены отдельно (`dotnet run --project MyaKBiplane.Server` и
`dotnet run --project MyaKBiplane.Client`), клиент автоматически заменяет `localhost`
в адресе сервера на имя хоста, по которому открыта страница, поэтому короткий код
комнаты работает и с телефона. В Development сервер принимает запросы с любого origin.

### Короткий код комнаты в Docker

В `docker-compose.debug.yml` nginx клиента проксирует `/hubs/` и `/ice` на контейнер
`server`. Если `Server:BaseUrl` пустой, клиент использует собственный origin, поэтому
на телефоне достаточно открыть `http://<LAN-IP>:5081` (или настроенный домен), создать
комнату и передать сопернику шестизначный код. Сервер при этом доступен и напрямую
на порту `SERVER_PORT` (по умолчанию `5080`).

## 3. Docker + домен

### 3.1. Клиент на 80 порту

Чтобы адрес был без `:5081`, в `debug.env` задайте:

```env
CLIENT_PORT=80
SERVER_PORT=5080
```

Запуск (как и раньше, без дополнительных файлов):

```powershell
.\compose-debug.cmd
```

Скрипт сам считает версию из git и передаёт её в `APP_VERSION`, поэтому версия в меню клиента
и в `GET /` сервера совпадает. Если нужен прямой вызов:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/compose-debug.ps1
```

### 3.2. DNS без дополнительного docker-файла

Я не завожу отдельный compose-файл: `dnsmasq` поднимается одной командой:

```powershell
docker run -d --name myak-dns --restart unless-stopped `
  -p 53:53/udp -p 53:53/tcp `
  andyshinn/dnsmasq:2.80 `
  --address=/ivan-pc.biplane/192.168.3.36 `
  --server=1.1.1.1 --server=8.8.8.8 --log-facility=-
```

IP `192.168.3.36` замените на свой LAN-IP и закрепите его за ПК в роутере.
DNS можно вообще не поднимать, если роутер умеет задать статическое имя хоста
`ivan-pc` и локальный домен `biplane` — тогда достаточно его настроек DHCP/DNS.

Дальше устройства должны спрашивать этот DNS. Есть три варианта:

1. **Лучший:** в роутере в настройках DHCP указать DNS-сервер `192.168.3.36`
   (DHCP option 6). Тогда всё в сети будет резолвить домен автоматически.
2. Вручную прописать DNS `192.168.3.36` в Wi-Fi на каждом устройстве.
3. На ПК — `C:\Windows\System32\drivers\etc\hosts`, на телефоне — приложение
   hosts-редактора (не везде возможно).

Если нужен только `.local` вместо `.biplane`, можно обойтись mDNS (Bonjour/Avahi)
и адресом `http://ivan-pc.local` — тогда контейнер с DNS не нужен вовсе.

### 3.3. Файрвол

Docker Desktop обычно сам добавляет правила, но проверьте:

```powershell
New-NetFirewallRule -DisplayName 'MyaK LAN DNS' -Direction Inbound -LocalPort 53 -Protocol UDP -Action Allow
New-NetFirewallRule -DisplayName 'MyaK LAN HTTP' -Direction Inbound -LocalPort 80 -Protocol TCP -Action Allow
```

Проверка с любого устройства:

```
http://ivan-pc.biplane
```

Если DNS ещё не подхватился:

```powershell
ipconfig /flushdns
```

На Android/iOS помогает переключение Wi-Fi или `nslookup ivan-pc.biplane 192.168.3.36`.

## Важное ограничение

Telegram Mini App требует **HTTPS**. Обычный локальный DNS даст только `http://`,
поэтому внутри Telegram адрес не откроется. Для Telegram нужен либо туннель с
HTTPS (Cloudflare Tunnel / ngrok), либо публичный GitHub Pages.
