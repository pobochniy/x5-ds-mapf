# Готовая сборка демо

| Файл | Что это |
|---|---|
| `x5dsmapf-demo-images.tar.xz` | образы `x5dsmapf/api-demo:prebuilt` (API и движок симуляции) и `x5dsmapf/web-demo:prebuilt` (сайт под nginx) |
| `migrate.sql` | схема базы: `dotnet ef migrations script --idempotent`, повторный запуск безопасен |

Запуск — `README.md`, «Способ 2». Compose — `docker-compose.prebuilt.yml`.

## Пересобрать (после правок кода)

Из корня репозитория:

```bash
docker compose -f docker-compose.demo.yml build
docker tag x5dsmapf-demo-api-demo:latest x5dsmapf/api-demo:prebuilt
docker tag x5dsmapf-demo-web-demo:latest x5dsmapf/web-demo:prebuilt
docker save x5dsmapf/api-demo:prebuilt x5dsmapf/web-demo:prebuilt | xz -T0 -6 > prebuilt/x5dsmapf-demo-images.tar.xz

# схема — только если менялись миграции
docker run --rm --entrypoint dotnet -v "$PWD/prebuilt:/out" x5dsmapf-demo-migrate-demo:latest \
  ef migrations script --idempotent -o /out/migrate.sql \
  --project src/X5DsMapf.Db --startup-project src/X5DsMapf.Api
```

После генерации `migrate.sql` проверить блоки с сырым SQL из миграций: EF не ставит `;`
перед `END IF;` (так было в `AssistantLiveRunAndSpendCaps`, строка `WHERE live.rn > 1);`),
и psql падает с `syntax error at or near "END"`.

Архив — до 100 МБ (лимит GitHub на файл). Каждая пересборка добавляет ~84 МБ в историю git,
поэтому пересобирать — один раз, перед сдачей.
