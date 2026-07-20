# Contributing

Спасибо за интерес к проекту.

1. Создайте fork и отдельную ветку.
2. Не добавляйте `bin`, `obj`, `dist`, `.codex`, пользовательские конфиги и скриншоты рабочего стола.
3. Сохраните совместимость с Windows 10 build 19045 и не добавляйте зависимость от `Windows.Graphics.Capture`.
4. Перед pull request выполните:

```powershell
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build -c Release --no-restore -p:TreatWarningsAsErrors=true
dotnet list package --vulnerable --include-transitive
```

Для изменений ввода или захвата опишите Windows build, конфигурацию мониторов и выполненные ручные проверки. Не прикладывайте скриншоты или логи с личными данными.
