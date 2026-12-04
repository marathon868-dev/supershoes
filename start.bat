@echo off
setlocal EnableExtensions
chcp 65001 >nul
title SuperShoes - локальный запуск
cd /d "%~dp0"

set "APP_URL=http://127.0.0.1:5168"
set "APP_PORT=5168"
set "DOTNET_URL=https://dotnet.microsoft.com/download/dotnet/10.0"
set "PG_URL=https://www.postgresql.org/download/windows/"
set "PG_HOST=127.0.0.1"
set "PG_PORT=5432"
set "PG_USER=postgres"
set "PG_DB=supershoes"

echo ==================================================
echo   SuperShoes - локальный запуск
echo ==================================================
echo.

rem ==================================================
rem 1. Проверка .NET SDK 10
rem ==================================================
echo [1/4] Проверяю .NET SDK 10...

where dotnet >nul 2>&1
if errorlevel 1 goto no_dotnet

dotnet --list-sdks | findstr /r /c:"^10\." >nul 2>&1
if errorlevel 1 goto no_dotnet

echo       OK: .NET SDK 10 найден.
echo.

rem ==================================================
rem 2. Проверка PostgreSQL
rem ==================================================
echo [2/4] Проверяю PostgreSQL...

rem Если строка подключения уже задана снаружи — локальную базу не трогаем.
if defined ConnectionStrings__Default goto pg_ready
if defined DATABASE_URL goto pg_ready

if not defined PGPASSWORD set "PGPASSWORD=postgres"

rem Клиент psql: PATH, затем стандартные каталоги установки.
set "PG_BIN="
for /f "delims=" %%P in ('where psql 2^>nul') do if not defined PG_BIN set "PG_BIN=%%~dpP"
if defined PG_BIN goto pg_client_found

if exist "%ProgramFiles%\PostgreSQL" for /d %%V in ("%ProgramFiles%\PostgreSQL\*") do if exist "%%~V\bin\psql.exe" set "PG_BIN=%%~V\bin\"

set "PG86=%ProgramFiles(x86)%"
if not defined PG_BIN if exist "%PG86%\PostgreSQL" for /d %%V in ("%PG86%\PostgreSQL\*") do if exist "%%~V\bin\psql.exe" set "PG_BIN=%%~V\bin\"

if not defined PG_BIN if exist "%LOCALAPPDATA%\PostgreSQL\17-portable\extract\pgsql\bin\psql.exe" set "PG_BIN=%LOCALAPPDATA%\PostgreSQL\17-portable\extract\pgsql\bin\"

if not defined PG_BIN goto no_postgres

:pg_client_found
call :check_port %PG_PORT%
if not errorlevel 1 goto pg_running

rem Порт закрыт: пробуем запустить переносимый PostgreSQL, если он есть.
if not exist "%PG_BIN%\pg_ctl.exe" goto start_service

set "PG_DATA="
if exist "%LOCALAPPDATA%\PostgreSQL\17-portable\data\PG_VERSION" set "PG_DATA=%LOCALAPPDATA%\PostgreSQL\17-portable\data"
if not defined PG_DATA if defined PGDATA if exist "%PGDATA%\PG_VERSION" set "PG_DATA=%PGDATA%"
if not defined PG_DATA goto start_service

echo       Сервер PostgreSQL не запущен, запускаю переносимую копию...
set "PG_LOG=%TEMP%\supershoes-postgres.log"
if exist "%LOCALAPPDATA%\PostgreSQL\17-portable\pg.log" set "PG_LOG=%LOCALAPPDATA%\PostgreSQL\17-portable\pg.log"
"%PG_BIN%\pg_ctl.exe" -D "%PG_DATA%" -l "%PG_LOG%" -o "-p %PG_PORT%" start >nul 2>&1

for /l %%I in (1,1,20) do (
    call :check_port %PG_PORT%
    if not errorlevel 1 goto pg_running
    timeout /t 1 /nobreak >nul
)

:start_service
rem Порт всё ещё закрыт: пробуем поднять службу PostgreSQL.
for /f "tokens=2" %%S in ('sc query type^= service state^= all ^| findstr /i /c:"SERVICE_NAME: postgresql"') do net start "%%S" >nul 2>&1
call :check_port %PG_PORT%
if errorlevel 1 goto pg_not_running

:pg_running
echo       OK: PostgreSQL отвечает на %PG_HOST%:%PG_PORT%.

rem Проверяем вход под пользователем postgres. Пароль по умолчанию — postgres.
"%PG_BIN%\psql.exe" -h %PG_HOST% -p %PG_PORT% -U %PG_USER% -d postgres -tAc "select 1" >nul 2>&1
if not errorlevel 1 goto pg_auth_ok

echo       Не удалось войти под пользователем %PG_USER%.
set /p "PGPASSWORD=Введите пароль пользователя postgres: "
"%PG_BIN%\psql.exe" -h %PG_HOST% -p %PG_PORT% -U %PG_USER% -d postgres -tAc "select 1" >nul 2>&1
if errorlevel 1 goto pg_auth_failed

:pg_auth_ok
"%PG_BIN%\psql.exe" -h %PG_HOST% -p %PG_PORT% -U %PG_USER% -d postgres -tAc "select 1 from pg_database where datname='%PG_DB%'" 2>nul | findstr /c:"1" >nul
if not errorlevel 1 goto db_ready

echo       Создаю базу %PG_DB%...
"%PG_BIN%\createdb.exe" -h %PG_HOST% -p %PG_PORT% -U %PG_USER% "%PG_DB%"
if errorlevel 1 goto db_failed

:db_ready
set "ConnectionStrings__Default=Host=%PG_HOST%;Port=%PG_PORT%;Database=%PG_DB%;Username=%PG_USER%;Password=%PGPASSWORD%"

:pg_ready
echo.

rem ==================================================
rem 3. Проверка, не запущен ли сайт уже
rem ==================================================
echo [3/4] Проверяю порт приложения %APP_PORT%...
call :check_port %APP_PORT%
if errorlevel 1 goto run_app

echo       Сайт уже запущен: %APP_URL%
start "" "%APP_URL%"
goto done

:run_app
echo       OK: порт свободен.
echo.

rem ==================================================
rem 4. Сборка и запуск
rem ==================================================
echo [4/4] Собираю и запускаю сайт...
echo       Адрес: %APP_URL%
echo       Остановка: Ctrl+C в этом окне.
echo.
echo       Первая сборка может занять 1-2 минуты.
echo.

start "" powershell -NoProfile -WindowStyle Hidden -Command "Start-Sleep -Seconds 8; Start-Process '%APP_URL%'"

set "ASPNETCORE_ENVIRONMENT=Development"
dotnet run --project SuperShoes.csproj --no-launch-profile --urls "%APP_URL%"
if errorlevel 1 goto run_failed
goto done

rem ==================================================
rem Подпрограммы
rem ==================================================
:check_port
powershell -NoProfile -Command "$c=New-Object Net.Sockets.TcpClient; try{$c.Connect('%PG_HOST%',%1); exit 0}catch{exit 1}finally{$c.Dispose()}" >nul 2>&1
exit /b %errorlevel%

rem ==================================================
rem Ошибки и подсказки
rem ==================================================
:no_dotnet
echo.
echo   .NET SDK 10 не найден.
echo   Открываю страницу загрузки: %DOTNET_URL%
echo.
start "" "%DOTNET_URL%"
echo   Установите .NET 10 SDK и запустите start.bat снова.
echo.
pause
exit /b 1

:no_postgres
echo.
echo   PostgreSQL не найден.
echo   Открываю страницу загрузки: %PG_URL%
echo.
start "" "%PG_URL%"
echo   Установите PostgreSQL 16/17, запомните пароль пользователя postgres
echo   и запустите start.bat снова.
echo.
pause
exit /b 1

:pg_not_running
echo.
echo   PostgreSQL установлен, но сервер не запущен.
echo   Запустите службу PostgreSQL (services.msc) или сервер вручную
echo   и запустите start.bat снова.
echo.
pause
exit /b 1

:pg_auth_failed
echo.
echo   Не удалось подключиться к PostgreSQL под пользователем %PG_USER%.
echo   Проверьте пароль. Если пароль другой, укажите его в appsettings.json:
echo   "Default": "Host=127.0.0.1;Port=5432;Database=supershoes;Username=postgres;Password=ВАШ_ПАРОЛЬ"
echo.
pause
exit /b 1

:db_failed
echo.
echo   Не удалось создать базу %PG_DB%.
echo   Создайте её вручную: createdb -U postgres %PG_DB%
echo.
pause
exit /b 1

:run_failed
echo.
echo   Сайт не запустился. Ошибка выше.
echo   Проверьте, что установлен .NET SDK 10 и PostgreSQL запущен.
echo.
pause
exit /b 1

:done
echo.
endlocal
exit /b 0
