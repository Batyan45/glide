using System;
using System.Collections.Generic;
using System.Globalization;

namespace RustyGestures
{
    internal static class L
    {
        static string language;
        static Dictionary<string, string> labels;

        static L() { Use(null); }

        internal static bool Ru
        {
            get { return language == "ru"; }
        }

        internal static void Use(string code)
        {
            string tag = (code ?? "").Trim();
            if (tag.Length == 0 || tag.Equals("system", StringComparison.OrdinalIgnoreCase))
                tag = CultureInfo.CurrentUICulture.Name;
            string[] parts = tag.ToLowerInvariant().Replace('_', '-').Split('-');
            string next = parts[0];
            switch (next)
            {
                case "ru": case "tr": case "de": case "es": case "fr": case "ko": break;
                case "zh":
                    foreach (string part in parts)
                    {
                        if (part == "hans" || part == "chs") break;
                        if (part == "hant" || part == "cht" || part == "tw" || part == "hk" || part == "mo")
                        {
                            next = "en";
                            break;
                        }
                    }
                    break;
                default: next = "en"; break;
            }
            if (next == language) return;
            labels = next == "en" || next == "ru" ? null : Translations(next);
            language = next;
        }

        internal static string T(string ru, string en)
        {
            if (Ru) return ru;
            string label;
            return labels != null && labels.TryGetValue(en, out label) ? label : en;
        }

        internal static string Action(Operation o)
        {
            switch (o)
            {
                case Operation.Desktop: return T("Показать рабочий стол", "Show desktop");
                case Operation.RestoreOrView: return T("Вернуть окна или обзор", "Restore or overview");
                case Operation.NextApp: return T("Следующее окно", "Next window");
                case Operation.PrevApp: return T("Предыдущее окно", "Previous window");
                case Operation.Search: return T("Поиск rustyfiles", "rustyfiles search");
                case Operation.NextDesk: return T("Стол справа", "Desktop on right");
                case Operation.PrevDesk: return T("Стол слева", "Desktop on left");
                case Operation.Notifications: return T("Уведомления Windows", "Windows notifications");
                case Operation.Overview: return T("Обзор окон rustyfiles", "rustyfiles overview");
                case Operation.Minimize: return T("Свернуть текущее окно", "Minimize active window");
                case Operation.Restore: return T("Вернуть свёрнутые", "Restore minimized");
                case Operation.PlayPause: return T("Пуск / пауза", "Play / pause");
                case Operation.VolumeUp: return T("Увеличить громкость", "Volume up");
                case Operation.VolumeDown: return T("Уменьшить громкость", "Volume down");
                case Operation.Mute: return T("Вкл. / выкл. звук", "Mute / unmute");
                case Operation.Back: return T("Назад", "Back");
                case Operation.Forward: return T("Вперёд", "Forward");
                case Operation.NextTab: return T("Следующая вкладка", "Next tab");
                case Operation.PrevTab: return T("Предыдущая вкладка", "Previous tab");
                case Operation.Files: return T("Открыть rustyfiles", "Open rustyfiles");
                case Operation.Windows: return T("Системный жест Windows", "Windows default");
                default: return T("Без действия", "No action");
            }
        }

        internal static string Direction(Gesture g)
        {
            switch (g)
            {
                case Gesture.Up3: case Gesture.Up4: return T("Вверх", "Up");
                case Gesture.Down3: case Gesture.Down4: return T("Вниз", "Down");
                case Gesture.Left3: case Gesture.Left4: return T("Влево", "Left");
                case Gesture.Right3: case Gesture.Right4: return T("Вправо", "Right");
                default: return T("Тап", "Tap");
            }
        }

        internal static string GestureName(Gesture g)
        {
            return ((int)g < 5 ? "3" : "4") + T(" пальца  ·  ", " fingers  ·  ") + Direction(g);
        }

        // Touchpad.cs also builds independently for HID tests. Translate its status at display time.
        internal static string Device(string hardware)
        {
            if (String.IsNullOrEmpty(hardware)) return "";
            if (Ru) return hardware;
            const string error = "Ошибка тачпада. ";
            if (hardware.StartsWith(error, StringComparison.Ordinal))
                return T(error, "Touchpad error. ") + Device(hardware.Substring(error.Length));
            switch (hardware)
            {
                case "Ожидание Precision Touchpad": return T(hardware, "Waiting for Precision Touchpad");
                case "Тачпад отключён": return T(hardware, "Touchpad disconnected");
                case "Неверный диапазон координат HID.": return T(hardware, "Invalid HID coordinate range.");
                case "Нет описания HID.": return T(hardware, "Missing HID descriptor.");
                case "Не удалось прочесть описание HID.": return T(hardware, "Could not read the HID descriptor.");
                case "Нет сведений о контактах HID.": return T(hardware, "Missing HID contact data.");
                case "Устройство не передаёт стандартные контакты Precision Touchpad.":
                    return T(hardware, "Device does not report standard Precision Touchpad contacts.");
                default:
                    return hardware.EndsWith(" мм", StringComparison.Ordinal)
                        ? hardware.Substring(0, hardware.Length - 2) + T("мм", "mm") : hardware;
            }
        }

        static Dictionary<string, string> Translations(string code)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            Action<string, string, string, string, string, string, string> add = (en, tr, de, es, fr, zh, ko) =>
            {
                switch (code)
                {
                    case "tr": result.Add(en, tr); break;
                    case "de": result.Add(en, de); break;
                    case "es": result.Add(en, es); break;
                    case "fr": result.Add(en, fr); break;
                    case "zh": result.Add(en, zh); break;
                    case "ko": result.Add(en, ko); break;
                }
            };

            add("No action", "İşlem yok", "Keine Aktion", "Sin acción", "Aucune action", "无操作", "동작 없음");
            add("Show desktop", "Masaüstünü göster", "Desktop anzeigen", "Mostrar escritorio", "Afficher le bureau", "显示桌面", "바탕 화면 표시");
            add("Restore or overview", "Geri yükle veya genel bakış", "Wiederherstellen / Übersicht", "Restaurar o ver ventanas", "Restaurer ou voir les fenêtres", "还原窗口或查看概览", "창 복원 또는 개요 보기");
            add("Next window", "Sonraki pencere", "Nächstes Fenster", "Ventana siguiente", "Fenêtre suivante", "下一个窗口", "다음 창");
            add("Previous window", "Önceki pencere", "Vorheriges Fenster", "Ventana anterior", "Fenêtre précédente", "上一个窗口", "이전 창");
            add("rustyfiles search", "rustyfiles araması", "rustyfiles-Suche", "Buscar en rustyfiles", "Recherche rustyfiles", "rustyfiles 搜索", "rustyfiles 검색");
            add("Desktop on right", "Sağdaki masaüstü", "Rechter Desktop", "Escritorio a la derecha", "Bureau de droite", "右侧桌面", "오른쪽 데스크톱");
            add("Desktop on left", "Soldaki masaüstü", "Linker Desktop", "Escritorio a la izquierda", "Bureau de gauche", "左侧桌面", "왼쪽 데스크톱");
            add("Windows notifications", "Windows bildirimleri", "Windows-Meldungen", "Notificaciones de Windows", "Notifications Windows", "Windows 通知", "Windows 알림");
            add("rustyfiles overview", "rustyfiles genel bakışı", "rustyfiles-Übersicht", "Vista general de rustyfiles", "Aperçu rustyfiles", "rustyfiles 窗口概览", "rustyfiles 창 개요");
            add("Minimize active window", "Etkin pencereyi küçült", "Aktives Fenster minimieren", "Minimizar ventana activa", "Réduire la fenêtre active", "最小化当前窗口", "활성 창 최소화");
            add("Restore minimized", "Küçültülenleri geri yükle", "Fenster wiederherstellen", "Restaurar minimizadas", "Restaurer les fenêtres", "还原最小化的窗口", "최소화된 창 복원");
            add("Play / pause", "Oynat / duraklat", "Wiedergabe / Pause", "Reproducir / pausar", "Lecture / pause", "播放 / 暂停", "재생 / 일시 중지");
            add("Volume up", "Sesi artır", "Lauter", "Subir volumen", "Augmenter le volume", "增大音量", "볼륨 높이기");
            add("Volume down", "Sesi azalt", "Leiser", "Bajar volumen", "Baisser le volume", "减小音量", "볼륨 낮추기");
            add("Mute / unmute", "Sesi kapat / aç", "Ton aus / an", "Silenciar / activar sonido", "Couper / rétablir le son", "静音 / 取消静音", "음소거 / 해제");
            add("Back", "Geri", "Zurück", "Atrás", "Retour", "后退", "뒤로");
            add("Forward", "İleri", "Vorwärts", "Adelante", "Suivant", "前进", "앞으로");
            add("Next tab", "Sonraki sekme", "Nächster Tab", "Pestaña siguiente", "Onglet suivant", "下一个标签页", "다음 탭");
            add("Previous tab", "Önceki sekme", "Vorheriger Tab", "Pestaña anterior", "Onglet précédent", "上一个标签页", "이전 탭");
            add("Open rustyfiles", "rustyfiles’ı aç", "rustyfiles öffnen", "Abrir rustyfiles", "Ouvrir rustyfiles", "打开 rustyfiles", "rustyfiles 열기");
            add("Up", "Yukarı", "Oben", "Arriba", "Haut", "上滑", "위로");
            add("Down", "Aşağı", "Unten", "Abajo", "Bas", "下滑", "아래로");
            add("Left", "Sola", "Links", "Izquierda", "Gauche", "左滑", "왼쪽");
            add("Right", "Sağa", "Rechts", "Derecha", "Droite", "右滑", "오른쪽");
            add("Tap", "Dokun", "Tippen", "Toque", "Appui", "轻点", "탭");
            add(" fingers  ·  ", " parmak  ·  ", " Finger  ·  ", " dedos  ·  ", " doigts  ·  ", " 指  ·  ", " 손가락  ·  ");

            add("Glide settings", "Glide ayarları", "Glide-Einstellungen", "Ajustes de Glide", "Paramètres de Glide", "Glide 设置", "Glide 설정");
            add("Pause", "Duraklat", "Pausieren", "Pausar", "Suspendre", "暂停", "일시 중지");
            add("Enable", "Etkinleştir", "Aktivieren", "Activar", "Activer", "启用", "사용");
            add("Test gestures", "Hareketleri dene", "Gesten testen", "Probar gestos", "Tester les gestes", "测试手势", "제스처 테스트");
            add("Quit", "Çıkış", "Beenden", "Salir", "Quitter", "退出", "종료");
            add("Glide  ·  test mode", "Glide  ·  test modu", "Glide  ·  Testmodus", "Glide  ·  modo de prueba", "Glide  ·  mode test", "Glide  ·  测试模式", "Glide  ·  테스트 모드");
            add("Glide  ·  paused", "Glide  ·  duraklatıldı", "Glide  ·  pausiert", "Glide  ·  en pausa", "Glide  ·  en pause", "Glide  ·  已暂停", "Glide  ·  일시 중지됨");
            add("Raw Input error", "Raw Input hatası", "Raw Input-Fehler", "Error de Raw Input", "Erreur Raw Input", "Raw Input 错误", "Raw Input 오류");
            add("Test mode  ·  Glide actions disabled", "Test modu  ·  Glide işlemleri kapalı", "Testmodus  ·  Glide-Aktionen aus", "Prueba  ·  acciones de Glide desactivadas", "Test  ·  actions de Glide désactivées", "测试模式  ·  Glide 操作已禁用", "테스트 모드  ·  Glide 동작 비활성화됨");
            add("Recognition paused", "Hareket algılama duraklatıldı", "Gestenerkennung pausiert", "Reconocimiento en pausa", "Détection suspendue", "手势识别已暂停", "제스처 인식 일시 중지됨");
            add("Paused  ·  quit Touch to resume", "Duraklatıldı  ·  devam etmek için Touch’ı kapatın", "Pausiert  ·  Zum Fortfahren Touch beenden", "En pausa  ·  cierra Touch para continuar", "En pause  ·  quittez Touch pour reprendre", "已暂停  ·  退出 Touch 后继续", "일시 중지됨  ·  Touch를 종료하여 재개");
            add("Waiting for the rustyfiles shell", "rustyfiles kabuğu bekleniyor", "Warte auf rustyfiles-Shell", "Esperando al shell de rustyfiles", "En attente du shell rustyfiles", "正在等待 rustyfiles 外壳", "rustyfiles 셸을 기다리는 중");
            add("rustyfiles shell  ·  active", "rustyfiles kabuğu  ·  etkin", "rustyfiles-Shell  ·  aktiv", "Shell de rustyfiles  ·  activo", "Shell rustyfiles  ·  actif", "rustyfiles 外壳  ·  已启用", "rustyfiles 셸  ·  활성 상태");
            add("Active in all shells", "Tüm kabuklarda etkin", "In allen Shells aktiv", "Activo en todos los shells", "Actif dans tous les shells", "已在所有外壳中启用", "모든 셸에서 활성화됨");
            add("    /    Fingers down   ", "    /    Parmak sayısı   ", "    /    Finger auf dem Pad   ", "    /    Dedos en el panel   ", "    /    Doigts posés   ", "    /    触碰手指数    ", "    /    접촉한 손가락   ");
            add("Invalid settings.json. Gestures paused.", "settings.json geçersiz. Hareketler duraklatıldı.", "settings.json ungültig. Gesten pausiert.", "settings.json no es válido. Gestos en pausa.", "settings.json non valide. Gestes suspendus.", "settings.json 无效。手势已暂停。", "settings.json이 올바르지 않아 제스처가 일시 중지되었습니다.");
            add("Save failed. ", "Kaydedilemedi. ", "Speichern fehlgeschlagen. ", "No se pudo guardar. ", "Échec de l’enregistrement. ", "保存失败。", "저장 실패. ");
            add("Switch windows", "Pencere değiştir", "Fenster wechseln", "Cambiar de ventana", "Changer de fenêtre", "切换窗口", "창 전환");
            add("Window ", "Pencere ", "Fenster ", "Ventana ", "Fenêtre ", "窗口 ", "창 ");
            add("Shortcut unavailable. Release held keys.", "Kısayol kullanılamıyor. Basılı tuşları bırakın.", "Kürzel nicht verfügbar. Tasten loslassen.", "Atajo no disponible. Suelta las teclas.", "Raccourci indisponible. Relâchez les touches.", "快捷键不可用。请松开按键。", "바로 가기 키를 사용할 수 없습니다. 누르고 있는 키를 놓으세요.");
            add("Installed rustyfiles.exe not found", "Yüklü rustyfiles.exe bulunamadı", "Installierte rustyfiles.exe nicht gefunden", "No se encontró rustyfiles.exe en la instalación", "rustyfiles.exe introuvable dans l’installation", "未找到已安装的 rustyfiles.exe", "설치된 rustyfiles.exe를 찾을 수 없음");
            add("rustyfiles.exe not found", "rustyfiles.exe bulunamadı", "rustyfiles.exe nicht gefunden", "No se encontró rustyfiles.exe", "rustyfiles.exe introuvable", "未找到 rustyfiles.exe", "rustyfiles.exe를 찾을 수 없음");
            add("Wait for the switcher to close.", "Pencere değiştirici kapanana kadar bekleyin.", "Warten, bis die Fensterauswahl geschlossen ist.", "Espera a que se cierre el selector.", "Attendez la fermeture du sélecteur.", "请等待窗口切换器关闭。", "창 전환 패널이 닫힐 때까지 기다리세요.");
            add("Switcher unavailable.", "Pencere değiştirici kullanılamıyor.", "Fensterauswahl nicht verfügbar.", "Selector no disponible.", "Sélecteur indisponible.", "窗口切换器不可用。", "창 전환 패널을 사용할 수 없습니다.");
            add("rustyfiles panel not focused. Select manually.", "rustyfiles paneli odakta değil. Pencereyi kendiniz seçin.", "rustyfiles hat keinen Fokus. Fenster manuell wählen.", "El panel de rustyfiles perdió el foco. Elige la ventana manualmente.", "Le panneau rustyfiles n’a pas le focus. Choisissez la fenêtre.", "rustyfiles 面板未获得焦点。请手动选择窗口。", "rustyfiles 패널에 포커스가 없습니다. 창을 직접 선택하세요.");

            add("Waiting for Precision Touchpad", "Precision Touchpad bekleniyor", "Warte auf Precision Touchpad", "Esperando al panel táctil de precisión", "En attente du pavé tactile de précision", "正在等待精确式触摸板", "정밀 터치패드를 기다리는 중");
            add("Touchpad disconnected", "Dokunmatik yüzey bağlantısı kesildi", "Touchpad getrennt", "Panel táctil desconectado", "Pavé tactile déconnecté", "触摸板已断开", "터치패드 연결 해제됨");
            add("Touchpad error. ", "Dokunmatik yüzey hatası. ", "Touchpad-Fehler. ", "Error del panel táctil. ", "Erreur du pavé tactile. ", "触摸板错误。", "터치패드 오류. ");
            add("Invalid HID coordinate range.", "HID koordinat aralığı geçersiz.", "Ungültiger HID-Koordinatenbereich.", "Intervalo de coordenadas HID no válido.", "Plage de coordonnées HID non valide.", "HID 坐标范围无效。", "HID 좌표 범위가 올바르지 않습니다.");
            add("Missing HID descriptor.", "HID tanımlayıcısı yok.", "HID-Deskriptor fehlt.", "Falta el descriptor HID.", "Descripteur HID manquant.", "缺少 HID 描述符。", "HID 설명자가 없습니다.");
            add("Could not read the HID descriptor.", "HID tanımlayıcısı okunamadı.", "HID-Deskriptor nicht lesbar.", "No se pudo leer el descriptor HID.", "Lecture du descripteur HID impossible.", "无法读取 HID 描述符。", "HID 설명자를 읽을 수 없습니다.");
            add("Missing HID contact data.", "HID temas verisi yok.", "HID-Kontaktdaten fehlen.", "Faltan datos de contacto HID.", "Données de contact HID manquantes.", "缺少 HID 触点数据。", "HID 접촉점 데이터가 없습니다.");
            add("Device does not report standard Precision Touchpad contacts.", "Aygıt standart Precision Touchpad temaslarını bildirmiyor.", "Gerät meldet keine standardmäßigen Precision-Touchpad-Kontakte.", "El dispositivo no envía contactos de Precision Touchpad estándar.", "L’appareil ne signale pas les contacts standard du pavé tactile de précision.", "设备未报告标准精确式触摸板触点。", "장치가 표준 정밀 터치패드 접촉점 정보를 제공하지 않습니다.");
            add("ms", "ms", "ms", "ms", "ms", "毫秒", "ms");
            add("mm", "mm", "mm", "mm", "mm", "毫米", "mm");

            add("Gestures", "Hareketler", "Gesten", "Gestos", "Gestes", "手势", "제스처");
            add("Sensitivity", "Hassasiyet", "Empfindlichkeit", "Sensibilidad", "Sensibilité", "灵敏度", "민감도");
            add("General", "Genel", "Allgemein", "General", "Général", "常规", "일반");
            add("Windows touchpad settings", "Windows dokunmatik yüzey ayarları", "Touchpad-Einstellungen in Windows", "Panel táctil de Windows", "Pavé tactile de Windows", "Windows 触摸板设置", "Windows 터치패드 설정");
            add("Desktop swipe", "Masaüstü geçişi", "Desktopwechsel", "Cambiar escritorio", "Changer de bureau", "切换桌面", "데스크톱 전환");
            add("Windows default", "Windows varsayılanı", "Windows-Standard", "Predeterminado de Windows", "Par défaut dans Windows", "Windows 默认", "Windows 기본값");
            add("Windows handles horizontal four-finger swipes.", "Dört parmakla yatay kaydırmayı Windows yönetir.", "Windows steuert das seitliche Wischen mit vier Fingern.", "Windows gestiona los gestos horizontales con cuatro dedos.", "Windows gère le balayage horizontal à quatre doigts.", "Windows 处理四指水平滑动。", "Windows가 네 손가락 수평 스와이프를 처리합니다.");
            add("Windows controls the animation at the edge.", "Kenardaki animasyonu Windows yönetir.", "Windows steuert die Animation am Rand.", "Windows controla la animación en el borde.", "Windows gère l’animation au bord de l’écran.", "边缘动画由 Windows 控制。", "화면 가장자리 애니메이션은 Windows가 제어합니다.");
            add("App switching", "Uygulama geçişi", "App-Wechsel", "Cambiar de aplicación", "Changer d’application", "切换应用", "앱 전환");
            add("Other gestures", "Diğer hareketler", "Weitere Gesten", "Otros gestos", "Autres gestes", "其他手势", "기타 제스처");
            add("Swipe distance for switching desktops.", "Masaüstü değiştirmek için kaydırma mesafesi.", "Wischstrecke für den Desktopwechsel.", "Distancia para cambiar de escritorio.", "Distance de balayage pour changer de bureau.", "切换桌面所需的滑动距离。", "데스크톱을 전환하는 데 필요한 스와이프 거리입니다.");
            add("Changes are saved automatically.", "Değişiklikler otomatik kaydedilir.", "Änderungen werden automatisch gespeichert.", "Los cambios se guardan automáticamente.", "Modifications enregistrées automatiquement.", "更改会自动保存。", "변경 사항은 자동으로 저장됩니다.");
            add("Three fingers", "Üç parmak", "Drei Finger", "Tres dedos", "Trois doigts", "三指", "세 손가락");
            add("Four fingers", "Dört parmak", "Vier Finger", "Cuatro dedos", "Quatre doigts", "四指", "네 손가락");
            add("Recognize gestures without running Glide actions.", "Hareketleri Glide işlemlerini çalıştırmadan algıla.", "Gesten erkennen, ohne Glide-Aktionen auszuführen.", "Detectar gestos sin ejecutar acciones de Glide.", "Détecter les gestes sans exécuter les actions de Glide.", "识别手势，不执行 Glide 操作。", "Glide 동작을 실행하지 않고 제스처만 인식합니다.");
            add("3-finger swipe ↔", "3 parmak ↔", "3 Finger ↔", "3 dedos ↔", "3 doigts ↔", "三指横滑 ↔", "세 손가락 스와이프 ↔");
            add("Horizontal distance to start a three-finger gesture.", "Üç parmaklı hareketi başlatmak için yatay mesafe.", "Seitliche Strecke zum Start einer Drei-Finger-Geste.", "Distancia horizontal para iniciar un gesto con tres dedos.", "Distance horizontale pour déclencher un geste à trois doigts.", "触发三指手势所需的水平距离。", "세 손가락 제스처를 시작하는 데 필요한 수평 거리입니다.");
            add("Window step", "Pencere adımı", "Fensterschritt", "Paso de ventana", "Pas de sélection", "窗口间距", "창 전환 간격");
            add("Distance per window once the panel is visible.", "Panel açıldıktan sonra pencere başına mesafe.", "Wischstrecke pro Fenster bei sichtbarer Auswahl.", "Distancia por ventana cuando se ve el panel.", "Distance par fenêtre une fois le panneau affiché.", "面板显示后每切换一个窗口所需的距离。", "패널이 표시된 후 창 하나를 전환하는 데 필요한 거리입니다.");
            add("Panel delay", "Panel gecikmesi", "Verzögerung", "Retardo del panel", "Délai du panneau", "面板延迟", "패널 열기 지연");
            add("Fast flicks allow up to 120 ms to lift for a direct switch. Zero opens the panel immediately.", "Hızlı geçiş için parmaklarınızı 120 ms içinde kaldırın. Sıfırda panel hemen açılır.", "Für den direkten Wechsel nach schnellem Wischen die Finger binnen 120 ms heben. Bei null öffnet sich die Auswahl sofort.", "Tras un gesto rápido, levanta los dedos en 120 ms para cambiar directamente. Con cero, el panel se abre al instante.", "Après un balayage rapide, levez les doigts sous 120 ms pour changer directement de fenêtre. À zéro, le panneau s’ouvre aussitôt.", "快速滑动后，在 120 毫秒内抬起手指可直接切换。设为零会立即打开面板。", "빠르게 스와이프한 뒤 120 ms 이내에 손가락을 떼면 바로 전환됩니다. 0으로 설정하면 패널이 즉시 열립니다.");
            add("Other swipes", "Diğer kaydırmalar", "Weitere Gesten", "Otros gestos", "Autres balayages", "其他滑动", "기타 스와이프");
            add("Lower to recognize shorter swipes.", "Daha kısa kaydırmalar için değeri azaltın.", "Für kürzere Wischgesten den Wert senken.", "Reduce el valor para detectar gestos más cortos.", "Diminuez la valeur pour détecter les balayages plus courts.", "调低数值以识别更短的滑动。", "값을 줄이면 더 짧은 스와이프도 인식합니다.");
            add("Tap duration", "Dokunma süresi", "Tippdauer", "Duración del toque", "Durée d’appui", "轻点时长", "탭 지속 시간");
            add("Maximum time until lift.", "Parmakları kaldırmak için en uzun süre.", "Maximale Zeit bis zum Abheben.", "Tiempo máximo para levantar los dedos.", "Durée maximale avant de lever les doigts.", "抬起手指前的最长时间。", "손가락을 떼기까지의 최대 시간입니다.");
            add("Only when rustyfiles replaces Explorer", "Yalnızca rustyfiles, Explorer’ın yerini aldığında", "Nur wenn rustyfiles den Explorer ersetzt", "Solo cuando rustyfiles sustituye al Explorador", "Uniquement si rustyfiles remplace l’Explorateur", "仅在 rustyfiles 替代资源管理器时启用", "rustyfiles가 Explorer를 대체하는 경우에만");
            add("Pause gestures while Touch is running", "Touch çalışırken hareketleri duraklat", "Gesten pausieren, solange Touch läuft", "Pausar los gestos mientras se ejecuta Touch", "Suspendre les gestes quand Touch est actif", "Touch 运行时暂停手势", "Touch 실행 중 제스처 일시 중지");
            add("Start at sign-in", "Oturum açınca başlat", "Bei Anmeldung starten", "Iniciar al iniciar sesión", "Lancer à la connexion", "登录时启动", "로그인 시 실행");
            add("Test profile", "Test profili", "Testprofil", "Perfil de prueba", "Profil de test", "测试配置", "테스트 프로필");
            add("rustyfiles window switcher", "rustyfiles pencere değiştirici", "rustyfiles-Fensterauswahl", "Selector de ventanas de rustyfiles", "Sélecteur de fenêtres rustyfiles", "rustyfiles 窗口切换器", "rustyfiles 창 전환 패널");
            add("Transparent switcher background for swipes", "Kaydırırken saydam değiştirici arka planı", "Transparenter Hintergrund beim Wischen", "Fondo transparente al deslizar", "Fond transparent du sélecteur lors du balayage", "滑动时使用透明切换器背景", "스와이프 시 창 전환 패널 배경 투명하게 표시");
            add("Reset gestures", "Hareketleri sıfırla", "Gesten zurücksetzen", "Restablecer gestos", "Réinitialiser les gestes", "重置手势", "제스처 초기화");
            add("Show tray icon", "Sistem tepsisinde simge göster", "Symbol im Infobereich anzeigen", "Mostrar icono en la bandeja del sistema", "Afficher l’icône dans la zone de notification", "显示系统托盘图标", "트레이 아이콘 표시");
            add("Hide window", "Pencereyi gizle", "Fenster ausblenden", "Ocultar ventana", "Masquer la fenêtre", "隐藏窗口", "창 숨기기");
            add("Open Glide again to return to settings.", "Ayarlara dönmek için Glide’ı tekrar açın.", "Öffnen Sie Glide erneut, um zu den Einstellungen zurückzukehren.", "Vuelve a abrir Glide para acceder a los ajustes.", "Rouvrez Glide pour accéder aux paramètres.", "再次打开 Glide 即可返回设置。", "설정으로 돌아가려면 Glide를 다시 여세요.");
            add("Gestures on", "Hareketler açık", "Gesten ein", "Gestos activos", "Gestes activés", "手势已开启", "제스처 켜짐");
            add("Gestures off", "Hareketler kapalı", "Gesten aus", "Gestos inactivos", "Gestes désactivés", "手势已关闭", "제스처 꺼짐");
            add("End test", "Testi bitir", "Test beenden", "Finalizar prueba", "Fin du test", "结束测试", "테스트 종료");
            add("Test mode", "Test modu", "Testmodus", "Modo de prueba", "Mode test", "测试模式", "테스트 모드");
            add("Make a gesture. Glide will only show the result.", "Bir hareket yapın. Glide yalnızca sonucu gösterir.", "Geste ausführen. Glide zeigt nur das Ergebnis an.", "Haz un gesto. Glide solo mostrará el resultado.", "Faites un geste. Glide affichera uniquement le résultat.", "请做出手势。Glide 只会显示结果。", "제스처를 수행하세요. Glide는 결과만 표시합니다.");
            add("Swipe down with three fingers, then up to restore windows.", "Üç parmakla aşağı kaydırın. Pencereleri geri yüklemek için yukarı kaydırın.", "Mit drei Fingern nach unten wischen. Zum Wiederherstellen nach oben wischen.", "Desliza tres dedos hacia abajo y luego hacia arriba para restaurar las ventanas.", "Balayez vers le bas avec trois doigts, puis vers le haut pour restaurer les fenêtres.", "三指下滑显示桌面，再上滑还原窗口。", "세 손가락으로 아래로 스와이프한 다음 위로 스와이프하면 창이 복원됩니다.");
            return result;
        }
    }
}
