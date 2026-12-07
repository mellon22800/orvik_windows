# Локальный API Orvik

Включается в **Настройки → Локальный API**. По умолчанию выключен.

- Адрес: `http://127.0.0.1:<порт>/` (порт по умолчанию `47831`)
- Слушает только loopback.
- Каждый запрос должен содержать заголовок `Authorization: Bearer <токен>` (токен — в настройках).
- Формат — JSON (UTF-8), поля в camelCase.
- Генерация идёт по одной: параллельные запросы `chat` ждут своей очереди.

## Эндпоинты

| Метод | Путь | Описание |
|---|---|---|
| GET | `/v1/status` | версия, имя личности, выбранная модель, доступность Ollama, идёт ли генерация |
| GET | `/v1/persona` | личность |
| GET | `/v1/memory` | записи памяти |
| GET | `/v1/goals` | цели (все статусы) |
| GET | `/v1/conversations` | список бесед |
| GET | `/v1/conversations/{id}/messages` | сообщения беседы |
| POST | `/v1/chat` | отправить сообщение |

### POST /v1/chat

Запрос:

```json
{ "conversationId": 3, "text": "Привет!" }
```

`conversationId` необязателен: без него создаётся новая беседа.

Ответ (200):

```json
{ "conversationId": 3, "reply": "…", "stopped": false, "error": null }
```

При ошибке модели — код 502 и текст в `error`. Ответ приходит целиком, когда генерация закончена
(на слабом железе это может занять десятки секунд — задайте клиенту большой таймаут).

Коды: `401` — нет/неверный токен, `400` — некорректный запрос, `404` — не найдено, `413` — слишком большой запрос.

## Пример для Godot 4 (GDScript)

```gdscript
extends Node

const BASE := "http://127.0.0.1:47831"
var token := "ВСТАВЬТЕ_ТОКЕН"

func ask(text: String) -> void:
    var http := HTTPRequest.new()
    http.timeout = 0.0  # без таймаута: локальная модель может отвечать долго
    add_child(http)
    http.request_completed.connect(_on_done.bind(http))
    var headers := ["Authorization: Bearer " + token, "Content-Type: application/json"]
    var body := JSON.stringify({"text": text})
    http.request(BASE + "/v1/chat", headers, HTTPClient.METHOD_POST, body)

func _on_done(result: int, code: int, _headers: PackedStringArray, body: PackedByteArray, http: HTTPRequest) -> void:
    http.queue_free()
    var data = JSON.parse_string(body.get_string_from_utf8())
    if code == 200:
        print(data["reply"])
    else:
        push_warning(str(code) + ": " + str(data))
```

Пример выше не проверялся запуском в Godot.

## Проверка из PowerShell

```powershell
$h = @{ Authorization = "Bearer ВАШ_ТОКЕН" }
Invoke-RestMethod http://127.0.0.1:47831/v1/status -Headers $h
```
