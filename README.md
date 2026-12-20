# TextSwitcher

TextSwitcher исправляет раскладку и регистр выделенного текста в Windows. Приложение работает в трее и предоставляет настройки автозамены, исключений и горячих клавиш.

## Загрузка

Готовый однофайловый EXE размещается в [выпусках GitHub](https://github.com/alecseybizenko777/TextSwitcher/releases). Установка не требуется. Запустите EXE и откройте настройки через значок в трее.

## Использование

- По умолчанию Ctrl+Alt исправляет раскладку выделенного текста.
- По умолчанию Ctrl+Shift меняет регистр выделенного текста.
- Сочетания и режимы преобразования можно изменить в настройках.
- «Исключения» содержат автозамену слов после пробела и правила замены символов при исправлении раскладки.
- На странице «Проверка» можно попробовать преобразование исходного текста кнопками или сохранёнными горячими клавишами.

## Сборка

Требуются Windows, .NET 10 SDK и доступ к NuGet для восстановления Microsoft Windows App SDK.

```powershell
dotnet restore TextSwitcher.sln
dotnet run --project tests/WinUiConversion -c Release
dotnet publish src/winui/TextSwitcher.csproj -c Release -o build/winui
```

Результат находится в `build/winui/TextSwitcher.exe`. Сборка C# и WinUI 3 публикуется одним EXE.

Лицензия MIT.
