# 0002. CI на GitHub Actions

Статус: принято, 15.12.2026

## Контекст
Разделы 03 и 26 v2.0 называют Azure DevOps. Код хранится на GitHub; Azure DevOps-проекта нет.

## Решение
CI — GitHub Actions (`.github/workflows/ci.yml`): build, тесты (включая Testcontainers), сборка Docker-образов,
проверка compose. Хостинг по-прежнему Azure. Деплой (CD) — отдельное решение перед фазой 6, с ручным approval.

## Альтернативы
Azure DevOps Pipelines — ещё один сервис и доступ при том же результате для CI.

## Последствия
Если позже понадобится Azure DevOps, шаги переносятся один к одному: это обычные команды `dotnet` и `docker`.
