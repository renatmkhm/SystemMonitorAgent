# System Monitor Agent

Windows Service на .NET 8, который собирает сведения о Windows-машине и отправляет их POST-запросом на HTTP API. Агент рассчитан на длительную работу: ошибки API не завершают процесс, payload складывается в retry-очередь, а состояние доступно через healthcheck.

## Возможности

- запуск как Windows Service и как консольное приложение через `--console`;
- сбор hostname, IP-адресов, версии Windows, uptime, CPU, RAM, дисков, процессов и наличия заданных процессов;
- POST JSON на настраиваемый HTTP API с timeout;
- bounded in-memory retry-очередь при недоступном API;
- логирование в файл и Windows Event Log;
- graceful shutdown через Generic Host, `BackgroundService`, `PeriodicTimer` и cancellation tokens;
- healthcheck endpoint `GET /health`;
- PowerShell-скрипты установки и удаления службы;
- unit-тесты.

## Требования

- Windows.
- .NET 8 SDK для сборки.
- PowerShell от администратора для установки/удаления службы.

## Сборка

```powershell
dotnet restore
dotnet build -c Release
dotnet test -c Release
dotnet publish .\src\SystemMonitorAgent\SystemMonitorAgent.csproj -c Release -r win-x64 --self-contained false -o .\publish
Copy-Item .\config\agentsettings.example.json .\publish\agentsettings.json -Force
```

## Конфигурация

Основной файл конфигурации должен лежать рядом с `SystemMonitorAgent.exe` и называться `agentsettings.json`. Пример есть в [config/agentsettings.example.json](config/agentsettings.example.json).

```json
{
  "ApiUrl": "http://localhost:5000/api/monitor",
  "CollectionIntervalSeconds": 30,
  "ProcessesToCheck": ["explorer", "svchost", "dotnet"],
  "LogFilePath": "logs/system-monitor-agent.log",
  "HttpTimeoutSeconds": 10,
  "RetryQueueMaxItems": 100,
  "Healthcheck": {
    "Enabled": true,
    "Port": 5055
  }
}
```

Если файл отсутствует или содержит некорректные значения, агент использует безопасные значения по умолчанию и пишет предупреждение в лог.

## Запуск в консольном режиме

```powershell
.\publish\SystemMonitorAgent.exe --console
```

Консольный режим удобен для проверки конфигурации, логов, retry-очереди и healthcheck без установки службы.

## Установка службы

Откройте PowerShell от администратора:

```powershell
.\scripts\install-service.ps1 -BinaryPath .\publish\SystemMonitorAgent.exe -Start
```

Для dry-run проверки:

```powershell
.\scripts\install-service.ps1 -BinaryPath .\publish\SystemMonitorAgent.exe -Start -WhatIf
```

Скрипт создает Windows Event Log source `SystemMonitorAgent`, регистрирует службу с автоматическим запуском и, если указан `-Start`, запускает ее.

## Управление службой

```powershell
Start-Service -Name SystemMonitorAgent
Stop-Service -Name SystemMonitorAgent
Get-Service -Name SystemMonitorAgent
```

## Удаление службы

```powershell
.\scripts\uninstall-service.ps1
```

Удалить также Event Log source:

```powershell
.\scripts\uninstall-service.ps1 -RemoveEventSource
```

Dry-run:

```powershell
.\scripts\uninstall-service.ps1 -WhatIf
```

## Проверка работы

1. Укажите доступный или тестовый `ApiUrl` в `publish\agentsettings.json`.
2. Запустите агент как службу или с `--console`.
3. Проверьте healthcheck:

```powershell
Invoke-RestMethod http://localhost:5055/health
```

Пример ответа:

```json
{
  "status": "healthy",
  "retryQueueLength": 0,
  "lastSuccessfulSendUtc": "2026-05-14T12:00:00+00:00",
  "lastError": null
}
```

Если API недоступен, агент продолжает работать, пишет ошибку в лог, увеличивает `retryQueueLength` и повторяет отправку позже.

## Логи

По умолчанию файловый лог находится рядом с опубликованным приложением:

```text
publish\logs\system-monitor-agent.log
```

Путь меняется параметром `LogFilePath`. События также пишутся в Windows Event Log: `Application`, source `SystemMonitorAgent`.

## JSON payload

Пример отправляемого JSON лежит в [docs/sample-payload.json](docs/sample-payload.json). Агент отправляет его методом `POST` как `application/json`.

Основные поля:

- `collectedAtUtc`;
- `hostname`;
- `ipAddresses`;
- `windowsVersion`;
- `uptimeSeconds`;
- `cpuUsagePercent`;
- `memory`;
- `disks`;
- `processes`;
- `processChecks`;
- `agent`.

## Архитектура

Приложение построено на .NET Generic Host. `Program` передает управление `HostFactory`, который загружает `agentsettings.json`, настраивает файловый лог, Windows Event Log, Windows Service integration и зависимости.

`MonitorWorker` выполняет основной цикл: сначала пытается отправить элементы из retry-очереди, затем собирает свежий payload через `SystemInfoCollector` и отправляет его через `HttpPayloadSender`. При ошибке отправки payload остается в bounded retry-очереди, состояние обновляется в `AgentHealthState`, а ошибка логируется.

`HealthcheckService` поднимает локальный TCP HTTP endpoint `/health`. Он не участвует в отправке метрик и нужен только для диагностики текущего состояния агента.
