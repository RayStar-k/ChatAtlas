# ChatAtlas для Android

[Скачать ChatAtlas.apk](https://github.com/RayStar-k/ChatAtlas/releases/latest/download/ChatAtlas.apk) для Android 7.0 (API 24) и новее. Файл содержит среду .NET и подходит для ARM64 и x86-64. Приложение работает локально.

## Первый запуск

**ChatAtlas** открывает пример «Выходные в Карелии». Нажмите **Открыть** и выберите экспорт WhatsApp в TXT или ZIP. Для просмотра вложений возьмите ZIP, содержащий переписку и файлы. Нажмите на имя автора для фильтрации, на сообщение для закладки, на фотографию для просмотра. При смене чата закладки сбрасываются.

<img src="https://raw.githubusercontent.com/RayStar-k/ChatAtlas/v1.0.0/docs/screenshots/android.png" alt="ChatAtlas на Android 15" width="320">

[Авторы фотографий и лицензии](samples/CREDITS.md)

## Сборка

Проект [ChatAtlas.Android](src/ChatAtlas.Android) использует нативные элементы Android и общие библиотеки C#. Десктопное решение можно собирать отдельно без Android SDK.

Для сборки под Linux нужны .NET 10 SDK с рабочей нагрузкой Android, JDK 21, Android SDK Platform 36, Build Tools 36.0.0, Platform Tools и OpenSSL. Если SDK установлены вне стандартных путей, задайте `JAVA_HOME` и `ANDROID_HOME`. Установите рабочую нагрузку командой `dotnet workload install android`, если она отсутствует.

Из корня репозитория выполните

```sh
./publish-android.sh
cd artifacts/android
sha256sum -c SHA256SUMS
```

Скрипт собирает `ChatAtlas.apk` и проверяет его подпись и выравнивание. При первой сборке создаёт ключ `ChatAtlas.p12` и пароль `ChatAtlas.pass` в `~/.local/share/mobile-signing` (или в `$XDG_DATA_HOME/mobile-signing`). Для другого пути задайте `APK_KEY_DIR`. Храните оба файла вне репозитория. Чтобы обновить приложение без удаления установленной версии, подпишите новый APK тем же ключом. У самостоятельно собранной версии и готового релиза ключи обычно различаются.

Для установки через ADB выполните из папки с APK

```sh
adb install -r ChatAtlas.apk
```
