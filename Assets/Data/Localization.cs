using System;
using System.Collections.Generic;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("AncientWarfare.Tests.EditMode")]

namespace AncientWarfare.Data
{
    public enum GameLanguage
    {
        English = 0,
        Russian = 1,
        Azerbaijani = 2,
    }

    // Shared UI localization. English strings are the stable keys so the existing data catalog
    // and UI code can keep their authored identifiers; T() falls back to English for untranslated
    // text. Selection is persisted separately from GameSettings so Data has no Presentation
    // dependency, and GameSettings.Reset() still restores English through ResetLanguage().
    public static class Localization
    {
        private const string Key = "aw.language";

        private static readonly string[][] Entries =
        {
            // Main menu and field manual
            new[] { "CUSTOM BATTLE", "СРАЖЕНИЕ", "XÜSUSİ DÖYÜŞ" },
            new[] { "CONTROLS", "УПРАВЛЕНИЕ", "İDARƏETMƏ" },
            new[] { "SETTINGS", "НАСТРОЙКИ", "TƏNLİFLƏR" },
            new[] { "QUIT", "ВЫХОД", "ÇIXIŞ" },
            new[] { "RESUME BATTLE", "ПРОДОЛЖИТЬ БОЙ", "DÖYÜŞÜ DAVAM ETDİR" },
            new[] { "ANCIENT\nWARFARE", "ДРЕВНЯЯ\nВОЙНА", "QƏDİM\nMÜHARİBƏ" },
            new[] { "C R E A T E D   B Y", "СОЗДАЛ", "HAZIRLAYAN" },
            new[] { "Controls", "Управление", "İdarəetmə" },
            new[] { "Back", "Назад", "Geri" },
            new[] { "Esc to go back", "Esc — вернуться", "Geri qayıtmaq üçün Esc" },
            new[] { "Rebind keys", "Переназначить клавиши", "Düymələri yenidən təyin et" },
            new[] { "Camera", "Камера", "Kamera" },
            new[] { "Selection", "Выбор", "Seçim" },
            new[] { "Orders", "Приказы", "Əmrlər" },
            new[] { "Army layouts", "Построения армии", "Ordu düzülüşləri" },
            new[] { "Battle", "Бой", "Döyüş" },
            new[] { "Pan across the battlefield", "Перемещение по полю боя", "Döyüş meydanında hərəkət" },
            new[] { "W A S D  /  Arrow keys", "W A S D  /  Стрелки", "W A S D  /  Ox düymələri" },
            new[] { "Pan with the mouse", "Перемещение мышью", "Siçanla hərəkət" },
            new[] { "Middle mouse drag", "Перетаскивание средней кнопкой", "Orta düymə ilə sürüklə" },
            new[] { "Zoom in or out", "Приближение и отдаление", "Yaxınlaşdırma və uzaqlaşdırma" },
            new[] { "Mouse wheel", "Колесо мыши", "Siçan təkəri" },
            new[] { "Rotate the camera", "Поворот камеры", "Kameranı fırlatmaq" },
            new[] { "Select a formation or draw a selection box", "Выбрать построение или выделить рамкой", "Düzülüş seçmək və ya çərçivə ilə seçmək" },
            new[] { "Left click  /  Left drag", "Левый клик  /  Левое перетаскивание", "Sol klik  /  Sol sürükləmə" },
            new[] { "Toggle a formation or add a selection box", "Добавить или убрать построение из выбора", "Düzülüşü seçimə əlavə etmək və ya çıxarmaq" },
            new[] { "Shift + Left click  /  Drag", "Shift + Левый клик  /  Перетаскивание", "Shift + Sol klik  /  Sürükləmə" },
            new[] { "Select all friendly formations", "Выбрать все дружественные построения", "Bütün dost düzülüşlərini seç" },
            new[] { "Cycle through formations", "Переключать построения", "Düzülüşlər arasında keç" },
            new[] { "Recall a group. Press twice to focus the camera.", "Вернуть группу. Двойное нажатие — камера к группе.", "Qrupu çağır. İki dəfə basdıqda kamera ona yönəlir." },
            new[] { "1–9", "1–9", "1–9" },
            new[] { "Recall a group into the current selection", "Добавить группу к текущему выбору", "Qrupu hazırkı seçimə əlavə et" },
            new[] { "Shift + 1–9", "Shift + 1–9", "Shift + 1–9" },
            new[] { "Save the selection as a group", "Сохранить выбор как группу", "Seçimi qrup kimi yadda saxla" },
            new[] { "Ctrl + 1–9", "Ctrl + 1–9", "Ctrl + 1–9" },
            new[] { "Add the selection to a saved group", "Добавить выбор к сохранённой группе", "Seçimi saxlanılmış qrupa əlavə et" },
            new[] { "Ctrl + Shift + 1–9", "Ctrl + Shift + 1–9", "Ctrl + Shift + 1–9" },
            new[] { "Remove the selection from a saved group", "Убрать выбор из сохранённой группы", "Seçimi saxlanılmış qrupdan çıxar" },
            new[] { "Ctrl + Alt + 1–9", "Ctrl + Alt + 1–9", "Ctrl + Alt + 1–9" },
            new[] { "Move to the ground point or attack an enemy", "Перейти к точке или атаковать врага", "Nöqtəyə hərəkət və ya düşmənə hücum" },
            new[] { "Right click", "Правый клик", "Sağ klik" },
            new[] { "Rally routing formations to a point", "Собрать отступающие построения в точке", "Qaçan düzülüşləri nöqtəyə topla" },
            new[] { "Preview the destination", "Предпросмотр пункта назначения", "Təyinat nöqtəsini önizlə" },
            new[] { "Hold right mouse", "Удерживать правую кнопку", "Sağ düyməni basılı tut" },
            new[] { "Set formation width and facing", "Задать ширину и направление построения", "Düzülüşün enini və istiqamətini təyin et" },
            new[] { "Right drag", "Правое перетаскивание", "Sağ sürükləmə" },
            new[] { "Turn selected formations right", "Повернуть выбранные построения вправо", "Seçilmiş düzülüşləri sağa çevir" },
            new[] { "Turn selected formations left", "Повернуть выбранные построения влево", "Seçilmiş düzülüşləri sola çevir" },
            new[] { "Turn the selected group right", "Повернуть выбранную группу вправо", "Seçilmiş qrupu sağa çevir" },
            new[] { "Turn the selected group left", "Повернуть выбранную группу влево", "Seçilmiş qrupu sola çevir" },
            new[] { "Change layout or number of files", "Изменить построение или число шеренг", "Quruluşu və ya sıra sayını dəyiş" },
            new[] { "Formation panel", "Панель построения", "Düzülüş paneli" },
            new[] { "Stop selected formations", "Остановить выбранные построения", "Seçilmiş düzülüşləri dayandır" },
            new[] { "Deploy the selected army in a line", "Развернуть армию в линию", "Seçilmiş orduyu xəttə düz" },
            new[] { "Deploy in a left echelon", "Развернуть в левый эшелон", "Sol eşelonda düz" },
            new[] { "Deploy in a right echelon", "Развернуть в правый эшелон", "Sağ eşelonda düz" },
            new[] { "Deploy in a column", "Развернуть в колонну", "Sütunda düz" },
            new[] { "Deploy in a wedge", "Развернуть клином", "Paz şəklində düz" },
            new[] { "Deploy in two lines", "Развернуть в две линии", "İki xəttə düz" },
            new[] { "Begin battle, pause or resume", "Начать, поставить на паузу или продолжить бой", "Döyüşü başla, dayandır və ya davam et" },
            new[] { "Increase battle speed", "Увеличить скорость боя", "Döyüş sürətini artır" },
            new[] { "Decrease battle speed", "Уменьшить скорость боя", "Döyüş sürətini azalt" },
            new[] { "Restart the battle", "Перезапустить бой", "Döyüşü yenidən başlat" },
            new[] { "Cancel an order gesture or open pause", "Отменить жест приказа или открыть паузу", "Əmr jestini ləğv et və ya pauzanı aç" },
            new[] { "Control hints  ·  Left click / box: select  ·  Shift: add  ·  Right click / drag: order  ·  Ctrl+1–9: save group  ·  R: rotate  ·  Space: begin  ·  Esc: pause",
                "Подсказки  ·  Левый клик / рамка: выбор  ·  Shift: добавить  ·  Правый клик / перетаскивание: приказ  ·  Ctrl+1–9: сохранить группу  ·  R: поворот  ·  Space: начало боя  ·  Esc: пауза",
                "İdarəetmə  ·  Sol klik / çərçivə: seçim  ·  Shift: əlavə et  ·  Sağ klik / sürükləmə: əmr  ·  Ctrl+1–9: qrupu saxla  ·  R: fırlat  ·  Space: başla  ·  Esc: pauza" },
            new[] { "Control hints  ·  Left click / box: select  ·  Shift: add  ·  Right click / drag: order  ·  Ctrl+1–9: group  ·  R: rotate  ·  Space: pause  ·  F5: restart",
                "Подсказки  ·  Левый клик / рамка: выбор  ·  Shift: добавить  ·  Правый клик / перетаскивание: приказ  ·  Ctrl+1–9: группа  ·  R: поворот  ·  Space: пауза  ·  F5: перезапуск",
                "İdarəetmə  ·  Sol klik / çərçivə: seçim  ·  Shift: əlavə et  ·  Sağ klik / sürükləmə: əmr  ·  Ctrl+1–9: qrup  ·  R: fırlat  ·  Space: pauza  ·  F5: yenidən başlat" },

            // Settings
            new[] { "Settings", "Настройки", "Tənliflər" },
            new[] { "Gameplay", "Игровой процесс", "Oyun prosesi" },
            new[] { "Interface", "Интерфейс", "İnterfeys" },
            new[] { "Audio", "Звук", "Audio" },
            new[] { "Graphics", "Графика", "Qrafika" },
            new[] { "Battle startup and formation behavior.", "Запуск боя и поведение построений.", "Döyüşün başlanması və düzülüş davranışı." },
            new[] { "Tune the speed of camera movement.", "Настройка скорости камеры.", "Kamera hərəkət sürətini tənzimlə." },
            new[] { "Choose which overlays appear on the battlefield.", "Выберите наложения на поле боя.", "Döyüş meydanındakı göstəriciləri seç." },
            new[] { "Control the score and interface clicks independently.", "Независимая настройка музыки и звуков интерфейса.", "Musiqi və interfeys səslərini ayrıca tənzimlə." },
            new[] { "Display mode, resolution, and performance.", "Режим отображения, разрешение и производительность.", "Ekran rejimi, ayırdetmə və performans." },
            new[] { "Select a binding, then press the new key. Esc cancels the change.", "Выберите действие и нажмите новую клавишу. Esc отменяет.", "Əməliyyatı seç və yeni düyməni bas. Esc ləğv edir." },
            new[] { "Language", "Язык", "Dil" },
            new[] { "English", "Английский", "İngiliscə" },
            new[] { "Russian", "Русский", "Rusca" },
            new[] { "Azerbaijani", "Азербайджанский", "Azərbaycanca" },
            new[] { "Battle speed", "Скорость боя", "Döyüş sürəti" },
            new[] { "Paused", "Пауза", "Pauza" },
            new[] { "Start battle paused", "Начинать бой на паузе", "Döyüş pauzada başlasın" },
            new[] { "Group rotation step", "Шаг поворота группы", "Qrup fırlatma addımı" },
            new[] { "Preserve group shape on move", "Сохранять форму группы при движении", "Hərəkətdə qrup formasını saxla" },
            new[] { "Show attack cursor", "Показывать курсор атаки", "Hücum kursorunu göstər" },
            new[] { "Pan speed", "Скорость перемещения", "Hərəkət sürəti" },
            new[] { "Zoom speed", "Скорость масштабирования", "Miqyas sürəti" },
            new[] { "Rotation speed", "Скорость поворота", "Fırlatma sürəti" },
            new[] { "Edge scrolling", "Прокрутка у края экрана", "Kənar boyunca sürükləmə" },
            new[] { "HUD scale", "Масштаб интерфейса", "İnterfeys miqyası" },
            new[] { "Show FPS counter", "Показывать счётчик FPS", "FPS sayğacını göstər" },
            new[] { "Show controls hints", "Показывать подсказки управления", "İdarəetmə məsləhətlərini göstər" },
            new[] { "Show formation labels", "Показывать названия построений", "Düzülüş etiketlərini göstər" },
            new[] { "Show deployment outlines", "Показывать границы развёртывания", "Yerləşdirmə sərhədlərini göstər" },
            new[] { "Animate menu highlights", "Анимировать выделение меню", "Menyu vurğusunu animasiya et" },
            new[] { "Master volume", "Общая громкость", "Ümumi səs" },
            new[] { "Play soundtrack", "Включить музыку", "Musiqi oynat" },
            new[] { "Music volume", "Громкость музыки", "Musiqi səsi" },
            new[] { "Interface click volume", "Громкость щелчков интерфейса", "İnterfeys klik səsi" },
            new[] { "Display mode", "Режим отображения", "Ekran rejimi" },
            new[] { "Resolution", "Разрешение", "Ayırdetmə" },
            new[] { "Vertical sync", "Вертикальная синхронизация", "Şaquli sinxronizasiya" },
            new[] { "Quality", "Качество", "Keyfiyyət" },
            new[] { "Frame rate limit", "Ограничение кадров", "Kadr sürəti limiti" },
            new[] { "Borderless Windowed", "Оконный без рамки", "Çərçivəsiz pəncərə" },
            new[] { "Exclusive Fullscreen", "Полноэкранный эксклюзивный", "Tam ekran eksklüziv" },
            new[] { "Windowed", "Оконный", "Pəncərəli" },
            new[] { "Native (", "Родное (", "Yerli (" },
            new[] { "Off", "Выкл.", "Bağlı" },
            new[] { "On", "Вкл.", "Açıq" },
            new[] { "Every 2nd VBlank", "Каждый 2-й VBlank", "Hər 2-ci VBlank" },
            new[] { "Every VBlank", "Каждый VBlank", "Hər VBlank" },
            new[] { "Default", "По умолчанию", "Standart" },
            new[] { "Uncapped", "Без ограничения", "Limitsiz" },
            new[] { " FPS", " FPS", " FPS" },
            new[] { "Press a key…", "Нажмите клавишу…", "Düymə basın…" },
            new[] { "Esc to go back. Changes save on exit.", "Esc — назад. Изменения сохраняются при выходе.", "Geri qayıtmaq üçün Esc. Dəyişikliklər çıxışda saxlanılır." },
            new[] { "Reset this tab", "Сбросить вкладку", "Bu sekmeyi sıfırla" },
            new[] { "Reset all", "Сбросить всё", "Hamısını sıfırla" },

            // Rebindable action labels
            new[] { "Begin / pause", "Начать / пауза", "Başla / pauza" },
            new[] { "Cycle selection", "Переключить выбор", "Seçimi dəyiş" },
            new[] { "Halt", "Стоп", "Dayan" },
            new[] { "Restart battle", "Перезапустить бой", "Döyüşü yenidən başlat" },
            new[] { "Battle speed up", "Увеличить скорость боя", "Döyüş sürətini artır" },
            new[] { "Battle speed down", "Уменьшить скорость боя", "Döyüş sürətini azalt" },
            new[] { "Select all friendlies", "Выбрать всех союзников", "Bütün müttəfiqləri seç" },
            new[] { "Rotate right", "Повернуть вправо", "Sağa çevir" },
            new[] { "Rotate left", "Повернуть влево", "Sola çevir" },
            new[] { "Group rotate right", "Группа вправо", "Qrupu sağa çevir" },
            new[] { "Group rotate left", "Группа влево", "Qrupu sola çevir" },
            new[] { "Army formation 1: line", "Построение армии 1: линия", "Ordu quruluşu 1: xətt" },
            new[] { "Army formation 2: echelon left", "Построение армии 2: эшелон влево", "Ordu quruluşu 2: sol eşelon" },
            new[] { "Army formation 3: echelon right", "Построение армии 3: эшелон вправо", "Ordu quruluşu 3: sağ eşelon" },
            new[] { "Army formation 4: column", "Построение армии 4: колонна", "Ordu quruluşu 4: sütun" },
            new[] { "Army formation 5: wedge", "Построение армии 5: клин", "Ordu quruluşu 5: paz" },
            new[] { "Army formation 6: double line", "Построение армии 6: две линии", "Ordu quruluşu 6: iki xətt" },

            // Custom Battle setup
            new[] { "Custom Battle", "Пользовательское сражение", "Xüsusi döyüş" },
            new[] { "Battlefield and rules", "Поле боя и правила", "Döyüş meydanı və qaydalar" },
            new[] { "Map", "Карта", "Xəritə" },
            new[] { "Weather", "Погода", "Hava" },
            new[] { "Map Default", "Как на карте", "Xəritə standartı" },
            new[] { "Battle mode", "Режим боя", "Döyüş rejimi" },
            new[] { "Battle time", "Время боя", "Döyüş vaxtı" },
            new[] { "CPU difficulty", "Сложность ИИ", "Süni intellekt çətinliyi" },
            new[] { "Field Battle", "Полевой бой", "Meydan döyüşü" },
            new[] { "Timed Battle", "Бой на время", "Vaxtlı döyüş" },
            new[] { "Hold Ground", "Удержание позиции", "Mövqeni saxla" },
            new[] { "City Siege", "Осада города", "Şəhər mühasirəsi" },
            new[] { "Easy", "Лёгкая", "Asan" },
            new[] { "Standard", "Стандартная", "Standart" },
            new[] { "Hard", "Сложная", "Çətin" },
            new[] { "Unlimited", "Без ограничения", "Limitsiz" },
            new[] { "2 minutes", "2 минуты", "2 dəqiqə" },
            new[] { "5 minutes", "5 минут", "5 dəqiqə" },
            new[] { "10 minutes", "10 минут", "10 dəqiqə" },
            new[] { "20 minutes", "20 минут", "20 dəqiqə" },
            new[] { "At the deadline, the army with the greater share of combat-ready troops wins.", "По истечении времени побеждает армия с большим числом боеспособных войск.", "Vaxt bitdikdə döyüşə hazır əsgərləri daha çox olan ordu qalib gəlir." },
            new[] { "Control the marked ground alone for 35 seconds total. If time expires, the longer hold wins.", "Удерживайте отмеченную территорию в одиночку суммарно 35 секунд. При истечении времени побеждает тот, кто удерживал её дольше.", "İşarələnmiş ərazini tək başına cəmi 35 saniyə saxla. Vaxt bitərsə, daha uzun saxlayan qalib gəlir." },
            new[] { "Storm the city and hold its flag alone for 45 seconds total. If time expires, the longer hold wins.", "Ворвитесь в город и удерживайте его флаг в одиночку суммарно 45 секунд. При истечении времени побеждает тот, кто удерживал его дольше.", "Şəhərə hücum et və bayrağını tək başına cəmi 45 saniyə saxla. Vaxt bitərsə, daha uzun saxlayan qalib gəlir." },
            new[] { "Defeat or rout the opposing army. If a time limit expires first, the battle is a draw.", "Разгромите или обратите в бегство вражескую армию. Если сначала истечёт время — ничья.", "Düşmən ordusunu məğlub et və ya qaçır. Vaxt əvvəl bitərsə, döyüş heç-heçə olur." },
            new[] { "Deploy Armies", "Развернуть армии", "Orduları yerləşdir" },
            new[] { "Army A", "Армия A", "Ordu A" },
            new[] { "Army B", "Армия B", "Ordu B" },
            new[] { "Player", "Игрок", "Oyunçu" },
            new[] { "Enemy", "Враг", "Düşmən" },
            new[] { "CPU", "ИИ", "Süni intellekt" },
            new[] { "Faction", "Фракция", "Fraksiya" },
            new[] { "Army preset", "Шаблон армии", "Ordu şablonu" },
            new[] { "Unavailable", "Недоступно", "Mövcud deyil" },
            new[] { "(none)", "(нет)", "(yox)" },
            new[] { "Preset roster", "Список шаблона", "Şablon siyahısı" },
            new[] { "Custom roster", "Свой список", "Xüsusi siyahı" },
            new[] { "Troops per unit", "Войск в отряде", "Dəstədə əsgər" },
            new[] { "Count", "Кол-во", "Say" },
            new[] { "formations", "строений", "düzülüş" },
            new[] { "soldiers", "солдат", "əsgər" },
            new[] { "Reset to preset", "Вернуть шаблон", "Şablona qaytar" },
            new[] { "Battle root is unavailable.", "Корень боя недоступен.", "Döyüş kökü mövcud deyil." },
            new[] { "Return to the menu before starting a battle.", "Вернитесь в меню перед началом боя.", "Döyüşə başlamazdan əvvəl menyuya qayıdın." },
            new[] { "The battle could not be started with these settings.", "Не удалось начать бой с этими настройками.", "Bu tənliflərlə döyüş başlanmadı." },
            new[] { "The faction catalog is empty.", "Список фракций пуст.", "Fraksiya kataloqu boşdur." },
            new[] { "The battlefield catalog is empty.", "Список карт пуст.", "Döyüş meydanları kataloqu boşdur." },
            new[] { "Select a valid faction for Army A.", "Выберите подходящую фракцию для армии A.", "A ordusu üçün geçərli fraksiya seçin." },
            new[] { "Select a valid faction for Army B.", "Выберите подходящую фракцию для армии B.", "B ordusu üçün geçərli fraksiya seçin." },
            new[] { "Select a valid battlefield.", "Выберите подходящее поле боя.", "Geçərli döyüş meydanı seçin." },
            new[] { "Select valid weather.", "Выберите подходящую погоду.", "Geçərli hava seçin." },
            new[] { "The player faction has no army preset.", "У фракции игрока нет шаблона армии.", "Oyunçu fraksiyasının ordu şablonu yoxdur." },
            new[] { "The enemy faction has no army preset.", "У фракции противника нет шаблона армии.", "Düşmən fraksiyasının ordu şablonu yoxdur." },
            new[] { "Select a valid player army preset.", "Выберите подходящий шаблон армии игрока.", "Oyunçu üçün geçərli ordu şablonu seçin." },
            new[] { "Select a valid enemy army preset.", "Выберите подходящий шаблон армии противника.", "Düşmən üçün geçərli ordu şablonu seçin." },
            new[] { "A faction id is missing.", "Отсутствует идентификатор фракции.", "Fraksiya identifikatoru yoxdur." },
            new[] { "An army preset id is missing.", "Отсутствует идентификатор шаблона армии.", "Ordu şablonunun identifikatoru yoxdur." },
            new[] { "The battlefield id is missing.", "Отсутствует идентификатор поля боя.", "Döyüş meydanının identifikatoru yoxdur." },
            new[] { "Add at least one formation to each army.", "Добавьте хотя бы одно построение в каждую армию.", "Hər orduya ən azı bir düzülüş əlavə edin." },
            new[] { "Clear", "Ясно", "Açıq" },
            new[] { "Overcast", "Пасмурно", "Buludlu" },
            new[] { "Rain", "Дождь", "Yağış" },
            new[] { "Fog", "Туман", "Duman" },
            new[] { "Storm", "Шторм", "Fırtına" },
            new[] { "Mist", "Дымка", "Çən" },
            new[] { "wind", "ветер", "külək" },
            new[] { "dry", "сухо", "quru" },
            new[] { "soft", "мягко", "yumşaq" },
            new[] { "mud", "грязь", "palçıq" },
            new[] { "Save", "Сохранить", "Yadda saxla" },
            new[] { "Load", "Загрузить", "Yüklə" },

            // Battle HUD
            new[] { "Spectator battle   ·   Both armies are CPU-controlled", "Режим наблюдателя   ·   Обе армии управляются ИИ", "Tamaşaçı döyüşü   ·   Hər iki ordu süni intellekt tərəfindən idarə olunur" },
            new[] { "Right-drag to place and face formations inside the marked ground", "Правое перетаскивание — разместить построение и задать направление в отмеченной зоне", "İşarələnmiş ərazidə düzülüş yerləşdirmək və istiqamətləndirmək üçün sağ sürüklə" },
            new[] { "Time left  ", "Осталось  ", "Qalan vaxt  " },
            new[] { "City Siege   ·   Gates {0} breached   ·   A {1}s / B {2}s   ·   Target {3}s", "Осада города   ·   Ворот прорвано: {0}   ·   A {1}s / B {2}s   ·   Цель {3}s", "Şəhər mühasirəsi   ·   {0} qapı yarıldı   ·   A {1}s / B {2}s   ·   Hədəf {3}s" },
            new[] { "Hold Ground   ·   A {0}s / B {1}s   ·   Target {2}s", "Удержание позиции   ·   A {0}s / B {1}s   ·   Цель {2}s", "Mövqeni saxla   ·   A {0}s / B {1}s   ·   Hədəf {2}s" },
            new[] { "BEGIN BATTLE", "НАЧАТЬ БОЙ", "DÖYÜŞÜ BAŞLA" },
            new[] { "Restart", "Перезапуск", "Yenidən başlat" },
            new[] { "Main Menu", "Главное меню", "Ana menyu" },
            new[] { "Menu", "Меню", "Menyu" },
            new[] { "Resume", "Продолжить", "Davam et" },
            new[] { "Pause", "Пауза", "Pauza" },
            new[] { "Slower", "Медленнее", "Daha yavaş" },
            new[] { "Faster", "Быстрее", "Daha sürətli" },
            new[] { "Start the fight (deployment ends)", "Начать бой (развёртывание завершится)", "Döyüşü başla (yerləşdirmə bitəcək)" },
            new[] { "Resume the battle", "Продолжить бой", "Döyüşü davam etdir" },
            new[] { "Pause the battle", "Поставить бой на паузу", "Döyüşü dayandır" },
            new[] { "Slower game speed", "Уменьшить скорость игры", "Oyun sürətini azalt" },
            new[] { "Faster game speed", "Увеличить скорость игры", "Oyun sürətini artır" },
            new[] { "Restart this battle from deployment", "Перезапустить бой с развёртывания", "Döyüşü yerləşdirmədən yenidən başlat" },
            new[] { "Return to the main menu (battle is kept)", "Вернуться в главное меню (бой сохранится)", "Ana menyuya qayıt (döyüş saxlanılır)" },
            new[] { "Quit the game", "Выйти из игры", "Oyundan çıx" },

            // Formation command dock
            new[] { "Line", "Линия", "Xətt" },
            new[] { "Column", "Колонна", "Sütun" },
            new[] { "Square", "Квадрат", "Kvadrat" },
            new[] { "Wedge", "Клин", "Paz" },
            new[] { "Loose", "Рассыпной", "Səpələnmiş" },
            new[] { "Phalanx", "Фаланга", "Falanga" },
            new[] { "Testudo", "Черепаха", "Testudo" },
            new[] { "Balanced line; no special strengths or weaknesses.", "Сбалансированная линия; без особых сильных и слабых сторон.", "Tarazlı xətt; xüsusi üstünlük və ya zəiflik yoxdur." },
            new[] { "Narrow and fast; ideal for corridors and flanking routes.", "Узкий и быстрый; идеален для теснин и обходных путей.", "Dar və sürətli; dəhlizlər və yan keçidlər üçün idealdır." },
            new[] { "All-round anti-cavalry hedgehog; steady under charge and panic.", "Круговая оборона против кавалерии; устойчива к атакам и панике.", "Hər tərəfli atlı əleyhinə müdafiə; hücum və panika qarşısında dayanıqlıdır." },
            new[] { "Fast shock formation; concentrates a breakthrough at the tip.", "Быстрое ударное построение; прорыв сосредоточен на острие.", "Sürətli zərbə quruluşu; yarılış uçda cəmləşir." },
            new[] { "Open skirmish order; hard to hit with missiles, fragile in melee.", "Рассыпной строй; трудно поразить стрелами, хрупок в ближнем бою.", "Səpələnmiş düzülüş; oxlara hədəf olmaq çətindir, yaxın döyüşdə zəifdir." },
            new[] { "Frontal spear wall; strong head-on, vulnerable on the flank.", "Фронтальная стена копий; сильна в лобовом бою, уязвима с фланга.", "Ön tərəfə nizə divarı; üzləşmədə güclü, yan tərəfdən həssasdır." },
            new[] { "Shield roof; excellent missile cover, slow and weak in melee.", "Щитовой свод; отличная защита от стрел, медленный и слабый в ближнем бою.", "Qalxan damı; oxlardan əla müdafiə, lakin yavaş və yaxın döyüşdə zəifdir." },
            new[] { "Echelon L", "Эшелон влево", "Sol eşelon" },
            new[] { "Echelon R", "Эшелон вправо", "Sağ eşelon" },
            new[] { "Double Line", "Две линии", "İki xətt" },
            new[] { "Unit Formation", "Построение отряда", "Dəstə düzülüşü" },
            new[] { "Army Arrangement", "Построение армии", "Ordu düzülüşü" },
            new[] { "Groups", "Группы", "Qruplar" },
            new[] { "Pick a layout, set the number of files, or turn this unit or the whole line.", "Выберите схему, число шеренг или поверните отряд либо всю линию.", "Quruluş, sıra sayı seçin və ya dəstəni bütün xətlə birlikdə çevirin." },
            new[] { "Arrange the selected army as one shape. Needs two or more units.", "Выстроить выбранную армию в одну фигуру. Нужно минимум два отряда.", "Seçilmiş orduyu vahid formaya düz. Ən azı iki dəstə lazımdır." },
            new[] { "Click a group to recall it, Shift to add it, Ctrl to store the current selection.", "Клик по группе — вернуть её, Shift — добавить, Ctrl — сохранить текущий выбор.", "Qrupu çağırmaq üçün klik, əlavə etmək üçün Shift, seçimi saxlamaq üçün Ctrl." },
            new[] { "LAYOUT", "СХЕМА", "QURULUŞ" },
            new[] { "FILES", "РЯДЫ", "SIRA" },
            new[] { "TURN UNIT", "ПОВОРОТ", "ÇEVİR" },
            new[] { "TURN GROUP", "ГРУППА", "QRUP" },
            new[] { "SHAPE", "ФОРМА", "FORMA" },
            new[] { "Click recall · Shift add to selection · Ctrl store selection", "Клик — вернуть · Shift — добавить к выбору · Ctrl — сохранить выбор", "Klik — çağır · Shift — seçimə əlavə et · Ctrl — seçimi saxla" },
            new[] { " unit selected", " отряд выбран", " dəstə seçildi" },
            new[] { " units selected", " отрядов выбрано", " dəstə seçildi" },
            new[] { "Group ", "Группа ", "Qrup " },
            new[] { "HALT", "СТОП", "DAYAN" },
            new[] { "Stop every selected unit where it stands", "Остановить все выбранные отряды на месте", "Bütün seçilmiş dəstələri olduğu yerdə dayandır" },
            new[] { "One file fewer (a narrower front)", "На одну шеренгу меньше (уже фронт)", "Bir sıra az (daha dar cəbhə)" },
            new[] { "One file more (a wider front)", "На одну шеренгу больше (шире фронт)", "Bir sıra çox (daha geniş cəbhə)" },
            new[] { " wide × ", " в ширину × ", " en × " },
            new[] { " deep = ", " в глубину = ", " dərinlik = " },
            new[] { " men", " чел.", " nəfər" },
            new[] { " files", " шеренг", " sıra" },
            new[] { "primary", "основной", "əsas" },
            new[] { "selected", "выбран", "seçildi" },
            new[] { "Unit ", "Отряд ", "Dəstə " },
            new[] { "Army arrangement needs two or more units selected", "Для построения армии нужно выбрать минимум два отряда", "Ordu düzülüşü üçün ən azı iki dəstə seçin" },
            new[] { "Set the selection to {0} formation", "Присвоить выбранным построение {0}", "Seçimə {0} quruluşu təyin et" },
            new[] { "Arrange the selected army as {0}", "Выстроить выбранную армию как {0}", "Seçilmiş orduyu {0} şəklində düz" },
            new[] { "Group {0}: click to recall · Shift to add · Ctrl to store", "Группа {0}: клик — вернуть · Shift — добавить · Ctrl — сохранить", "Qrup {0}: klik — çağır · Shift — əlavə et · Ctrl — saxla" },
            new[] { "Turn each unit {0} left, in place", "Повернуть каждый отряд на {0} влево на месте", "Hər dəstəni olduğu yerdə {0} sola çevir" },
            new[] { "Turn each unit {0} right, in place", "Повернуть каждый отряд на {0} вправо на месте", "Hər dəstəni olduğu yerdə {0} sağa çevir" },
            new[] { "Pivot the whole line {0} left around its centre", "Повернуть всю линию на {0} влево вокруг центра", "Bütün xətti mərkəzi ətrafında {0} sola fırlat" },
            new[] { "Pivot the whole line {0} right around its centre", "Повернуть всю линию на {0} вправо вокруг центра", "Bütün xətti mərkəzi ətrafında {0} sağa fırlat" },
            new[] { "{0} units selected · each keeps its own layout and files", "Выбрано отрядов: {0} · у каждого своё построение и число шеренг", "{0} dəstə seçildi · hər biri öz quruluşunu və sıra sayını saxlayır" },

            // Unit cards
            new[] { "Archer", "Лучник", "Oxatan" },
            new[] { "Infantry", "Пехота", "Piyada" },
            new[] { "Cavalry", "Кавалерия", "Süvari" },
            new[] { "Sword", "Меч", "Qılınc" },
            new[] { "Spear", "Копьё", "Nizə" },
            new[] { "Axe", "Топор", "Balta" },
            new[] { "Lance", "Пика", "Pika" },
            new[] { "ATK", "АТК", "HÜC" },
            new[] { "DEF", "ЗАЩ", "MÜD" },
            new[] { "ARM", "БРОН", "ZİR" },
            new[] { "MOR", "ДУХ", "MOR" },
            new[] { "SPD", "СКОР", "SÜR" },
            new[] { "AMM", "ПАТР", "CƏM" },
            new[] { "FORM", "ФОРМ", "FORM" },
            new[] { "MEN", "ЛЮДИ", "ADAM" },
            new[] { "ROUTING", "БЕГУТ", "QAÇIR" },

            // Pause and results
            new[] { "RESUME", "ПРОДОЛЖИТЬ", "DAVAM ET" },
            new[] { "RESTART BATTLE", "ПЕРЕЗАПУСТИТЬ БОЙ", "DÖYÜŞÜ YENİDƏN BAŞLAT" },
            new[] { "MAIN MENU", "ГЛАВНОЕ МЕНЮ", "ANA MENYU" },
            new[] { "PAUSED", "ПАУЗА", "PAUZA" },
            new[] { "The battle waits for your command", "Бой ждёт вашего приказа", "Döyüş əmrinizi gözləyir" },
            new[] { "Fight Again", "Новый бой", "Yenidən döyüş" },
            new[] { "Draw", "Ничья", "Heç-heçə" },
            new[] { "Defeat", "Поражение", "Məğlubiyyət" },
            new[] { "Victory", "Победа", "Qələbə" },
            new[] { " wins", " побеждает", " qalib gəlir" },
            new[] { "Army destroyed", "Армия уничтожена", "Ordu məhv edildi" },
            new[] { "Army routed", "Армия обращена в бегство", "Ordu qaçırıldı" },
            new[] { "Time expired", "Время истекло", "Vaxt bitdi" },
            new[] { "Ground secured", "Территория захвачена", "Ərazi tutuldu" },
            new[] { "Flag captured", "Флаг захвачен", "Bayraq tutuldu" },
            new[] { "PLAYER", "ИГРОК", "OYUNÇU" },
            new[] { "Formation", "Построение", "Düzülüş" },
            new[] { "Deployed", "Развёрнуто", "Yerləşdirildi" },
            new[] { "Survived", "Выжило", "Sağ qaldı" },
            new[] { "Lost", "Потеряно", "İtirildi" },
            new[] { "Total", "Всего", "Cəmi" },
            new[] { "Routed survivors  ", "Выжило в бегстве  ", "Qaçan sağ qalanlar  " },
            new[] { "squad", "отряд", "dəstə" },

            // Factions, armies, units and maps
            new[] { "Rome", "Рим", "Roma" },
            new[] { "Carthage", "Карфаген", "Karfagen" },
            new[] { "Gauls", "Галлы", "Qallar" },
            new[] { "Greeks", "Греки", "Yunanlar" },
            new[] { "Epirote League", "Эпирский союз", "Epir ittifaqı" },
            new[] { "Consular Legion", "Консульский легион", "Konsul leqionu" },
            new[] { "Triplex Acies", "Тройной строй", "Üçxətt düzülüş" },
            new[] { "Cavalry Screen", "Кавалерийский заслон", "Süvari pərdəsi" },
            new[] { "Hannibal's Host", "Войско Ганнибала", "Hannibalın ordusu" },
            new[] { "Mercenary Line", "Линия наёмников", "Muzdlu xətti" },
            new[] { "Cavalry Raid", "Кавалерийский рейд", "Süvari hücumu" },
            new[] { "Gallic Warband", "Гальская дружина", "Qall dəstəsi" },
            new[] { "Archer Screen", "Прикрытие лучников", "Oxatan pərdəsi" },
            new[] { "Wild Charge", "Дикая атака", "Vəhşi hücum" },
            new[] { "Hoplite Phalanx", "Фаланга гоплитов", "Goplil falangası" },
            new[] { "Spartan Vanguard", "Спартанский авангард", "Sparta öncüsü" },
            new[] { "Combined Arms", "Смешанные рода войск", "Qarışıq qoşunlar" },
            new[] { "Epirote Phalanx", "Эпирская фаланга", "Epir falangası" },
            new[] { "Pyrrhic Strike", "Удар Пирра", "Pirr zərbəsi" },
            new[] { "Siege Train", "Осадный обоз", "Mühasirə qatarı" },
            new[] { "Seleucid Empire", "Селевкидская империя", "Selevkid imperiyası" },
            new[] { "Seleucid Phalanx", "Селевкидская фаланга", "Selevkid falangası" },
            new[] { "Cataphract Hammer", "Молот катафрактов", "Katafrakt çəkici" },
            new[] { "Hellenistic Mix", "Эллинистический смешанный строй", "Ellenistik qarışıq qoşun" },
            new[] { "Legionary", "Легионер", "Leqioner" },
            new[] { "Principes", "Принципы", "Principes" },
            new[] { "Hastati", "Гастаты", "Hastati" },
            new[] { "Triarii", "Триарии", "Triarii" },
            new[] { "Militia", "Ополчение", "Milis" },
            new[] { "Velites", "Велиты", "Velites" },
            new[] { "Auxilia", "Вспомогательные войска", "Köməkçi qoşun" },
            new[] { "Equites", "Всадники", "Equites" },
            new[] { "Sagittarii", "Стрелки", "Sagittarii" },
            new[] { "Consul", "Консул", "Konsul" },
            new[] { "Libyan Spearmen", "Ливийские копейщики", "Liviya nizəçiləri" },
            new[] { "Sacred Band", "Священный отряд", "Müqəddəs dəstə" },
            new[] { "Numidian Cavalry", "Нумидийская кавалерия", "Numidiya süvarisi" },
            new[] { "Carthaginian Cavalry", "Карфагенская кавалерия", "Karfagen süvarisi" },
            new[] { "Phoenician Archers", "Финикийские лучники", "Fenikiya oxatanları" },
            new[] { "Balearic Slingers", "Балеарские пращники", "Balear sapandçıları" },
            new[] { "Iberian Swordsmen", "Иберийские мечники", "İber qılıncçıları" },
            new[] { "Hannibal", "Ганнибал", "Hannibal" },
            new[] { "Gallic Warrior", "Гальский воин", "Qall döyüşçüsü" },
            new[] { "Gaesatae", "Гесаты", "Gaesatae" },
            new[] { "Gallic Cavalry", "Гальская кавалерия", "Qall süvarisi" },
            new[] { "Gallic Noble Cavalry", "Гальская знать", "Qall zadegan süvarisi" },
            new[] { "Gallic Spearmen", "Гальские копейщики", "Qall nizəçiləri" },
            new[] { "Gallic Archers", "Гальские лучники", "Qall oxatanları" },
            new[] { "Gallic Slingers", "Гальские пращники", "Qall sapandçıları" },
            new[] { "Chieftain", "Вождь", "Başçı" },
            new[] { "Hoplite", "Гоплит", "Goplil" },
            new[] { "Spartan Royal Guard", "Спартанская стража", "Sparta kral qvardiyası" },
            new[] { "Peltast", "Пелтаст", "Peltast" },
            new[] { "Companion Cavalry", "Кавалерия сподвижников", "Yoldaş süvarisi" },
            new[] { "Thessalian Cavalry", "Фессалийская кавалерия", "Fessaliya süvarisi" },
            new[] { "Greek Heavy Cavalry", "Греческая тяжёлая кавалерия", "Yunan ağır süvarisi" },
            new[] { "Greek Archers", "Греческие лучники", "Yunan oxatanları" },
            new[] { "Strategos", "Стратег", "Strategos" },
            new[] { "Epirote Phalangite", "Эпирский фалангит", "Epir falangiti" },
            new[] { "Molossian Guard", "Молосская стража", "Moloss qvardiyası" },
            new[] { "Corinthian Hoplite", "Коринфский гоплит", "Korinf goplili" },
            new[] { "Tarentine Cavalry", "Тарентская кавалерия", "Tarent süvarisi" },
            new[] { "Molossian Cavalry", "Молосская кавалерия", "Moloss süvarisi" },
            new[] { "Cretan Archers", "Критские лучники", "Krit oxatanları" },
            new[] { "Acarnanian Javelinmen", "Акарнанские дротики", "Akarnan nizəçiləri" },
            new[] { "War Elephant", "Боевой слон", "Döyüş fili" },
            new[] { "Torsion Ballista", "Торсионная баллиста", "Burulmalı ballista" },
            new[] { "Pyrrhus", "Пирр", "Pirr" },
            new[] { "Seleucid Phalangite", "Селевкидский фалангит", "Selevkid falangiti" },
            new[] { "Silver Shield", "Серебряный щит", "Gümüş qalxan" },
            new[] { "Antiochian Hoplite", "Антиохийский гоплит", "Antioxiya goplili" },
            new[] { "Cataphract", "Катафракт", "Katafrakt" },
            new[] { "Companion Lancer", "Копейщик-сподвижник", "Yoldaş nizəçisi" },
            new[] { "Cretan Bowmen", "Критские лучники", "Krit oxatanları" },
            new[] { "Javelin Skirmisher", "Дротиковый застрельщик", "Nizə skirmişeri" },
            new[] { "Camel Archer", "Верблюжий лучник", "Dəvə oxatanı" },
            new[] { "Scythed Chariot", "Колесница с серпами", "Oraqlı döyüş arabası" },
            new[] { "Antiochus", "Антиох", "Antiox" },
            new[] { "Seleucid Ballista", "Селевкидская баллиста", "Selevkid ballistası" },
            new[] { "Parthia", "Парфия", "Parfiya" },
            new[] { "Parthian Host", "Парфянское войско", "Parfiya ordusu" },
            new[] { "Cataphract Charge", "Атака катафрактов", "Katafrakt hücumu" },
            new[] { "Horse Archer Screen", "Заслон конных лучников", "Atlı oxatan pərdəsi" },
            new[] { "Parthian Horse Archer", "Парфянский конный лучник", "Parfiya atlı oxatanı" },
            new[] { "Parthian Cataphract", "Парфянский катафракт", "Parfiya katafraktı" },
            new[] { "Parthian Noble Cavalry", "Парфянская знать", "Parfiya zadəgan süvarisi" },
            new[] { "Median Spearmen", "Мидийские копейщики", "Midiya nizəçiləri" },
            new[] { "Eastern Hillman", "Восточный горец", "Şərq dağlısı" },
            new[] { "Parthian Foot Archers", "Парфянские пешие лучники", "Parfiya piyada oxatanları" },
            new[] { "Surena", "Сурена", "Surena" },
            new[] { "Ptolemaic Egypt", "Птолемеевский Египет", "Ptolemey Misiri" },
            new[] { "Ptolemaic Phalanx", "Птолемеевская фаланга", "Ptolemey falangası" },
            new[] { "Nile Levy", "Нильское ополчение", "Nil milisi" },
            new[] { "Elephant Guard", "Слоновья стража", "Fil qvardiyası" },
            new[] { "Ptolemaic Phalangite", "Птолемеевский фалангит", "Ptolemey falangiti" },
            new[] { "Machimoi", "Махимои", "Maximoylar" },
            new[] { "Galatian Mercenary", "Галатский наёмник", "Qalat muzdlu döyüşçüsü" },
            new[] { "Ptolemaic Companion Cavalry", "Кавалерия сподвижников Птолемея", "Ptolemey yoldaş süvarisi" },
            new[] { "Egyptian Archers", "Египетские лучники", "Misir oxatanları" },
            new[] { "Egyptian Slingers", "Египетские пращники", "Misir sapandçıları" },
            new[] { "African Elephant", "Африканский слон", "Afrika fili" },
            new[] { "Ptolemy", "Птолемей", "Ptolemey" },
            new[] { "Rally", "Сплочение", "Toplan!" },
            new[] { "Army", "Армия", "Ordu" },
            new[] { "Coast", "Побережье", "Sahil" },
            new[] { "A seaward watch post overlooks a shingle beach and the old harbor road.", "Приморский пост смотрит на галечный пляж и старую портовую дорогу.", "Sahil gözətçi postu çınqıl çimərliyə və köhnə liman yoluna baxır." },
            new[] { "Desert", "Пустыня", "Səhra" },
            new[] { "Palm groves and a caravan shelter mark the approaches to the oasis.", "Пальмовые рощи и караванный приют отмечают подходы к оазису.", "Xurma bağları və karvan sığınacağı oazisə yolları göstərir." },
            new[] { "Forest", "Лес", "Meşə" },
            new[] { "A logging lane cuts through a dense forest past an abandoned woodland shrine.", "Лесовозная тропа идёт через густой лес мимо заброшенной рощи.", "Ağacçılıq yolu sıx meşədən keçərək tərk edilmiş meşə məbədinin yanından keçir." },
            new[] { "Plains", "Равнина", "Düzənlik" },
            new[] { "Farm lanes, pasture walls and a roadside sanctuary break up the open meadow.", "Проселки, пастбищные стены и придорожное святилище оживляют открытый луг.", "Təsərrüfat yolları, otlaq divarları və yol kənarındakı məbəd açıq çəmənliyi bölür." },
            new[] { "Mountain Pass", "Горный перевал", "Dağ keçidi" },
            new[] { "A paved saddle threads between exposed scree and a pair of old customs posts.", "Мощёное седло вьётся между открытой осыпью и парой старых таможенных постов.", "Daş döşəli keçid açıq qaya yığını ilə iki köhnə gömrük postu arasından keçir." },
            new[] { "River Crossing", "Переправа через реку", "Çay keçidi" },
            new[] { "Exactly two crossings connect the banks: the western stone bridge and the central ford.", "Берега соединяют ровно две переправы: западный каменный мост и центральный брод.", "Sahilləri yalnız iki keçid birləşdirir: qərb daş körpüsü və mərkəzi dayazlıq." },
            new[] { "Ruined Crossroads", "Разрушенная развилка", "Xaraba kəsişmə" },
            new[] { "A ruined settlement surrounds the stone road junction, with courtyards on both flanks.", "Разрушенное поселение окружает каменный перекрёсток; дворы лежат по обеим сторонам.", "Xaraba məskən daş yol kəsişməsini əhatə edir, hər iki tərəfdə həyətlər var." },
            new[] { "Wooded Valley", "Лесистая долина", "Meşəli vadi" },
            new[] { "Low mist fills the valley below a riverside hamlet and watch towers.", "Низкая дымка наполняет долину под приречной деревней и сторожевыми башнями.", "Alçaq çən çay kənarındakı kənd və gözətçi qüllələrinin altındakı vadini doldurur." },
            new[] { "Desert Outpost", "Пустынный форпост", "Səhra qalası" },
            new[] { "A garrison, caravan tents and palms cluster around the fortified watering hole.", "Гарнизон, караванные шатры и пальмы теснятся у укреплённого водопоя.", "Qarnizon, karvan çadırları və xurma ağacları möhkəmləndirilmiş su mənbəyi ətrafında toplaşır." },
            new[] { "Cannae", "Канны", "Kannalar" },
            new[] { "An open wheat plain with dry watercourses and two fortified river camps. Space for cavalry to swing wide.", "Открытая пшеничная равнина с сухими руслами и двумя укреплёнными лагерями. Простор для кавалерийского охвата.", "Açıq buğda düzənliyi, quru arxlar və iki möhkəmləndirilmiş çay düşərgəsi. Süvari üçün geniş manevr sahəsi." },
            new[] { "Zama", "Зама", "Zama" },
            new[] { "Sun-scorched rolling ground, scattered wells and a line of hastily dug earthworks.", "Выжженная солнцем холмистая местность, колодцы и спешно вырытые земляные укрепления.", "Günəş yandırmış təpəli ərazi, quyular və tələsik qazılmış torpaq istehkamları." },
            new[] { "Gaugamela", "Гавгамелы", "Qavqamela" },
            new[] { "A vast dusty plain crossed by dry canals, with a royal camp and trampled mustering grounds. Open ground for massed cavalry.", "Обширная пыльная равнина, пересечённая сухими каналами, с царским лагерем и вытоптанными плацами. Простор для массовой кавалерии.", "Geniş tozlu düzənlik, quru kanallar, kral düşərgəsi və tapdanmış toplanma meydanları. Kütləvi süvari üçün açıq sahə." },
            new[] { "Hillfort", "Хольмфорт", "Təpə qalası" },
            new[] { "A timber palisade rings a hilltop village. Three gates lead to the flag in the yard.", "Деревянный частокол окружает деревню на холме. Три ворот ведут к флагу во дворе.", "Taxta hasar təpə kəndini əhatə edir. Üç qapı həyətdəki bayrağa aparır." },
            new[] { "Walled City", "Укреплённый город", "Divarlı şəhər" },
            new[] { "A stone curtain wall guards a merchant town. Two gates face each other across the forum.", "Каменная стена защищает торговый город. Двое ворот стоят друг против друга у форума.", "Daş divar ticarət şəhərini qoruyur. İki qapı forumun əks tərəflərində durur." },
            new[] { "Great City", "Великий город", "Böyük şəhər" },
            new[] { "A great stone city with towered gates. Fight through the streets to the flag on the citadel square.", "Большой каменный город с башенными воротами. Пробейтесь по улицам к флагу на цитадельной площади.", "Qülləli qapıları olan böyük daş şəhər. Küçələrdən keçərək qala meydanındakı bayrağa çat." },
            new[] { "Border Fortress", "Пограничная крепость", "Sərhəd qalası" },
            new[] { "A frontier fortress on a windswept ridge. Break a gate, then hold the courtyard flag.", "Пограничная крепость на продуваемом ветром хребте. Проломите ворота и удержите флаг во дворе.", "Küləkli silsilədə sərhəd qalası. Qapını yarıb həyətdəki bayrağı saxla." },
            // Rome II camera style, battle notifications and control manual (2.4+)
            new[] { "Camera style", "Стиль камеры", "Kamera tərzi" },
            new[] { "Classic Total War", "Классический TW", "Klassik Total War" },
            new[] { "Free Camera", "Свободная камера", "Sərbəst kamera" },
            new[] { "The gate has been breached!", "Врата пробиты!", "Qapı sındırıldı!" },
            new[] { "A formation has routed!", "Построение в панике!", "Düzülüş panikaya düşdü!" },
            new[] { "Your general has fallen!", "Ваш генерал погиб!", "Sərkərdəniz həlak oldu!" },
            new[] { "The enemy general has fallen!", "Вражеский генерал погиб!", "Düşmən sərkərdəsi həlak oldu!" },
            new[] { "Your army is breaking!", "Ваша армия дрогнула!", "Ordunuz dağılır!" },
            new[] { "The enemy army is breaking!", "Вражеская армия дрогнула!", "Düşmən ordusu dağılır!" },
            new[] { "Tilt the camera up or down", "Наклон камеры вверх или вниз", "Kameranı yuxarı və ya aşağı əy" },
            new[] { "Raise or lower the camera", "Поднять или опустить камеру", "Kameranı qaldır və ya endir" },
            new[] { "Jump to the latest battle event", "Перейти к последнему событию боя", "Son döyüş hadisəsinə keç" },
            new[] { "Tactical map view", "Тактическая карта", "Taktiki xəritə" },
            new[] { "Unbound (rebind in Settings)", "Не назначено (задайте в настройках)", "Təyin olunmayıb (Parametrlərdə təyin edin)" },
            new[] { "Select the next friendly formation", "Выбрать следующее дружественное построение", "Növbəti dost düzülüşü seç" },
            new[] { "Select the previous friendly formation", "Выбрать предыдущее дружественное построение", "Əvvəlki dost düzülüşü seç" },
            new[] { "Pan to the general", "Камера к генералу", "Kameranı sərkərdəyə yönəlt" },
            new[] { "Pan to the selected formation", "Камера к выбранному построению", "Kameranı seçilmiş düzülüşə yönəlt" },
            new[] { "About face (turn 180 degrees)", "Разворот на 180°", "180 dərəcə dön" },
            new[] { "Cancel orders (halt)", "Отменить приказы (стой)", "Əmrləri ləğv et (dayan)" },
            new[] { "Cinematic unit camera", "Кинематографическая камера отряда", "Kinematik dəstə kamerası" },
            new[] { "Telescopic camera zoom", "Телескопическое приближение", "Teleskopik yaxınlaşdırma" },
            new[] { "Toggle free camera mode", "Свободная камера (вкл./выкл.)", "Sərbəst kamera rejimi" },
            new[] { "Toggle battle HUD", "Скрыть / показать интерфейс боя", "Döyüş interfeysini gizlət / göstər" },
            new[] { "Orbit camera / pan with mouse", "Вращение / сдвиг камеры мышью", "Kameranı siçanla fırlat / sürüşdür" },
            new[] { "Save / recall camera bookmark", "Сохранить / загрузить ракурс камеры", "Kamera mövqeyini saxla / çağır" },
            new[] { "W A S D  /  Arrow keys (Shift fast)", "W A S D  /  Стрелки (Shift быстро)", "W A S D  /  Oxlar (Shift sürətli)" },
            new[] { "Middle drag  /  Shift+Middle drag", "СКМ вращ.  /  Shift+СКМ сдвиг", "Orta düymə  /  Shift+Orta düymə" },
            new[] { "Ctrl+F1–F4  /  F1–F4", "Ctrl+F1–F4  /  F1–F4", "Ctrl+F1–F4  /  F1–F4" },
            new[] { "Balance of Power", "Соотношение сил", "Güc balansı" },
            new[] { "Battering Ram", "Таран", "Qoçbaşı" },
            new[] { "Ram Gate", "Таранить врата", "Qapını vur" },
            new[] { "Free Cam", "Своб. камера", "Sərbəst kam." },
            new[] { "Tactical", "Тактика", "Taktiki" },
            new[] { "Fresh", "Свежий", "Gümrah" },
            new[] { "Active", "Бодрый", "Fəal" },
            new[] { "Winded", "Запыхался", "Təngnəfəs" },
            new[] { "Tired", "Устал", "Yorğun" },
            new[] { "Exhausted", "Истощён", "Taqətsiz" },
            new[] { "Intact", "Целы", "Sağlam" },
            new[] { "Battered", "Повреждены", "Zədəli" },
            new[] { "Critical", "Критично", "Kritik" },
            new[] { "Breached", "Пробиты", "Sınıq" },
        };

        private static readonly Dictionary<string, string>[] s_Lang = new Dictionary<string, string>[3];
        // Fonts are cached per (language, size). Keying by size alone reused the English Georgia
        // face after switching to Russian/Azerbaijani, so the documented OS fallback chain never
        // took effect for glyphs Georgia lacks (ə, ğ, ı, ş).
        private static readonly Dictionary<long, Font> s_Fonts = new Dictionary<long, Font>();
        private static bool _loaded;
        private static GameLanguage _language = GameLanguage.English;

        public static GameLanguage Language => _language;
        public static int StyleVersion { get; private set; }

        public static string LanguageName(GameLanguage language)
        {
            switch (language)
            {
                case GameLanguage.Russian: return T("Russian");
                case GameLanguage.Azerbaijani: return T("Azerbaijani");
                default: return T("English");
            }
        }

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            for (int l = 0; l < s_Lang.Length; l++) s_Lang[l] = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < Entries.Length; i++)
            {
                string[] row = Entries[i];
                s_Lang[0][row[0]] = row[0];
                s_Lang[1][row[0]] = row[1];
                s_Lang[2][row[0]] = row[2];
            }
            int stored = PlayerPrefs.GetInt(Key, (int)GameLanguage.English);
            _language = (GameLanguage)Mathf.Clamp(stored, 0, s_Lang.Length - 1);
        }

        public static void SetLanguage(GameLanguage language, bool persist = true)
        {
            EnsureLoaded();
            GameLanguage next = (GameLanguage)Mathf.Clamp((int)language, 0, s_Lang.Length - 1);
            if (next == _language && !persist) return;
            _language = next;
            if (persist)
            {
                PlayerPrefs.SetInt(Key, (int)_language);
                PlayerPrefs.Save();
            }
            StyleVersion++;
        }

        public static void Save()
        {
            EnsureLoaded();
            PlayerPrefs.SetInt(Key, (int)_language);
        }

        public static void ResetLanguage() => SetLanguage(GameLanguage.English);

        public static string T(string english)
        {
            if (string.IsNullOrEmpty(english)) return english;
            EnsureLoaded();
            return s_Lang[(int)_language].TryGetValue(english, out string value) ? value : english;
        }

        public static string F(string formatKey, params object[] args)
        {
            string format = T(formatKey);
            return args == null || args.Length == 0 ? format : string.Format(format, args);
        }

        public static bool Has(string english)
        {
            EnsureLoaded();
            return s_Lang[1].ContainsKey(english) && s_Lang[2].ContainsKey(english);
        }

        public static IEnumerable<string> Keys
        {
            get
            {
                EnsureLoaded();
                return s_Lang[0].Keys;
            }
        }

        // Cyrillic and Azerbaijani-specific Latin letters (ə, ğ, ı, ş) need a wider fallback
        // chain than the original Georgia-only OS font. Fonts are cached per language and size so
        // IMGUI views can reassign them every frame without leaking dynamic font objects.
        internal static long FontCacheKey(GameLanguage language, int size)
            => (((long)language) << 32) | (uint)Mathf.Max(8, size);

        // Diagnostic for locale tests: distinct languages must occupy distinct cache entries.
        internal static int FontCacheCount => s_Fonts.Count;

        public static Font FontFor(int size)
        {
            int px = Mathf.Max(8, size);
            long key = FontCacheKey(_language, px);
            if (s_Fonts.TryGetValue(key, out Font font) && font != null) return font;
            string[] families = _language == GameLanguage.English
                ? new[] { "Georgia", "Times New Roman", "Arial" }
                : new[] { "Segoe UI", "Arial", "Tahoma", "Times New Roman" };
            font = Font.CreateDynamicFontFromOSFont(families, px);
            if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", px);
            s_Fonts[key] = font;
            return font;
        }

        public static void ApplyFonts(params GUIStyle[] styles)
        {
            if (styles == null) return;
            for (int i = 0; i < styles.Length; i++)
            {
                GUIStyle style = styles[i];
                if (style == null) continue;
                Font font = FontFor(style.fontSize);
                // Assigning the same font every OnGUI pass invalidates the IMGUI style cache.
                // Only touch the style when the locale actually changed the face.
                if (style.font != font) style.font = font;
            }
        }
    }
}
