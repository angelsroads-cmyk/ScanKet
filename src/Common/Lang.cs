// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ScanKet
{
    /// <summary>Interface strings in 8 languages. Order in every array: en, ru, zh, es, it, fr, de, ko.</summary>
    public static partial class Lang
    {
        public static readonly string[] Codes = { "en", "ru", "zh", "es", "it", "fr", "de", "ko" };
        public static readonly string[] NativeNames = { "English", "Русский", "简体中文", "Español", "Italiano", "Français", "Deutsch", "한국어" };

        static int index = 0;

        public static string Code
        {
            get { return Codes[index]; }
            set
            {
                int i = Array.IndexOf(Codes, (value ?? "").ToLowerInvariant());
                index = i < 0 ? 0 : i;
            }
        }

        public static string DetectSystem()
        {
            string two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
            return Array.IndexOf(Codes, two) >= 0 ? two : "en";
        }

        public static string T(string key)
        {
            string[] v;
            if (D.TryGetValue(key, out v) || D2.TryGetValue(key, out v) || D3.TryGetValue(key, out v)) return index < v.Length && v[index] != null ? v[index] : v[0];
            return key;
        }

        /// <summary>Text of the current language from an array in the order of Codes (falls back to English).</summary>
        public static string Pick(string[] v)
        {
            if (v == null || v.Length == 0) return "";
            return index < v.Length && v[index] != null ? v[index] : v[0];
        }

        public static string F(string key, params object[] args)
        {
            return string.Format(CultureInfo.CurrentCulture, T(key), args);
        }

        static readonly Dictionary<string, string[]> D = new Dictionary<string, string[]>
        {
            // ---------- main window ----------
            {"app_sub", new[]{"Disk space analyzer","Анализатор дискового пространства","磁盘空间分析器","Analizador de espacio en disco","Analizzatore di spazio su disco","Analyseur d'espace disque","Speicherplatz-Analyse","디스크 공간 분석기"}},
            {"drives", new[]{"DRIVES","ДИСКИ","驱动器","UNIDADES","UNITÀ","LECTEURS","LAUFWERKE","드라이브"}},
            {"choose_folder", new[]{"Scan folder…","Выбрать папку…","选择文件夹…","Elegir carpeta…","Scegli cartella…","Choisir un dossier…","Ordner wählen…","폴더 선택…"}},
            {"back", new[]{"Back (Alt+←)","Назад (Alt+←)","后退 (Alt+←)","Atrás (Alt+←)","Indietro (Alt+←)","Précédent (Alt+←)","Zurück (Alt+←)","뒤로 (Alt+←)"}},
            {"forward", new[]{"Forward (Alt+→)","Вперёд (Alt+→)","前进 (Alt+→)","Adelante (Alt+→)","Avanti (Alt+→)","Suivant (Alt+→)","Vorwärts (Alt+→)","앞으로 (Alt+→)"}},
            {"up", new[]{"Up one level (Backspace)","На уровень вверх (Backspace)","上一级 (Backspace)","Subir un nivel (Retroceso)","Livello superiore (Backspace)","Niveau supérieur (Retour arrière)","Eine Ebene höher (Rücktaste)","상위 폴더로 (Backspace)"}},
            {"home", new[]{"Back to scan root (Home)","К корню анализа (Home)","返回根目录 (Home)","Raíz del análisis (Inicio)","Radice dell'analisi (Home)","Racine de l'analyse (Origine)","Zum Scan-Stamm (Pos1)","검사 루트로 (Home)"}},
            {"refresh", new[]{"Rescan (F5)","Пересканировать (F5)","重新扫描 (F5)","Volver a analizar (F5)","Rianalizza (F5)","Réanalyser (F5)","Neu scannen (F5)","다시 검사 (F5)"}},
            {"stop", new[]{"Stop scanning (Esc)","Остановить (Esc)","停止扫描 (Esc)","Detener (Esc)","Ferma (Esc)","Arrêter (Échap)","Stopp (Esc)","검사 중지 (Esc)"}},
            {"summarize", new[]{"Summarize small files","Суммарно: мелкие файлы вместе","合并显示小文件","Agrupar archivos pequeños","Raggruppa file piccoli","Regrouper les petits fichiers","Kleine Dateien zusammenfassen","작은 파일 묶어 보기"}},
            {"depth_less", new[]{"Fewer rings (−)","Меньше колец (−)","减少层数 (−)","Menos anillos (−)","Meno anelli (−)","Moins d'anneaux (−)","Weniger Ringe (−)","링 줄이기 (−)"}},
            {"depth_more", new[]{"More rings (+)","Больше колец (+)","增加层数 (+)","Más anillos (+)","Più anelli (+)","Plus d'anneaux (+)","Mehr Ringe (+)","링 늘리기 (+)"}},
            {"delete_tip", new[]{"Delete to Recycle Bin (Del)","Удалить в корзину (Del)","删除到回收站 (Del)","Eliminar a la papelera (Supr)","Elimina nel Cestino (Canc)","Supprimer vers la corbeille (Suppr)","In den Papierkorb (Entf)","휴지통으로 삭제 (Del)"}},
            {"size", new[]{"SIZE","РАЗМЕР","大小","TAMAÑO","DIMENSIONE","TAILLE","GRÖSSE","크기"}},
            {"files", new[]{"FILES","ФАЙЛОВ","文件","ARCHIVOS","FILE","FICHIERS","DATEIEN","파일"}},
            {"folders", new[]{"FOLDERS","ПАПОК","文件夹","CARPETAS","CARTELLE","DOSSIERS","ORDNER","폴더"}},
            {"free", new[]{"FREE SPACE","СВОБОДНО","可用空间","ESPACIO LIBRE","SPAZIO LIBERO","ESPACE LIBRE","FREIER PLATZ","여유 공간"}},
            {"of_total", new[]{"of {0}","из {0}","共 {0}","de {0}","di {0}","sur {0}","von {0}","전체 {0}"}},
            {"info", new[]{"INFO","ИНФОРМАЦИЯ","信息","INFORMACIÓN","INFORMAZIONI","INFORMATIONS","INFO","정보"}},
            {"largest", new[]{"LARGEST HERE","КРУПНЕЙШЕЕ ЗДЕСЬ","此处最大项","LO MÁS GRANDE","I PIÙ GRANDI","LES PLUS GROS","GRÖSSTE HIER","가장 큰 항목"}},
            {"types", new[]{"FILE TYPES","ТИПЫ ФАЙЛОВ","文件类型","TIPOS DE ARCHIVO","TIPI DI FILE","TYPES DE FICHIERS","DATEITYPEN","파일 형식"}},
            {"folder", new[]{"Folder","Папка","文件夹","Carpeta","Cartella","Dossier","Ordner","폴더"}},
            {"file", new[]{"File","Файл","文件","Archivo","File","Fichier","Datei","파일"}},
            {"link", new[]{"Link (not followed)","Ссылка (не учитывается)","链接（不跟随）","Enlace (no se sigue)","Collegamento (non seguito)","Lien (non suivi)","Verknüpfung (nicht verfolgt)","링크 (따라가지 않음)"}},
            {"group", new[]{"{0} small files","{0} мелких файлов","{0} 个小文件","{0} archivos pequeños","{0} file piccoli","{0} petits fichiers","{0} kleine Dateien","작은 파일 {0}개"}},
            {"modified", new[]{"Modified","Изменён","修改时间","Modificado","Modificato","Modifié","Geändert","수정한 날짜"}},
            {"share", new[]{"of parent folder","от родительской папки","占上级文件夹","de la carpeta superior","della cartella superiore","du dossier parent","des übergeordneten Ordners","상위 폴더 대비"}},
            {"ready", new[]{"Ready","Готово","就绪","Listo","Pronto","Prêt","Bereit","준비됨"}},
            {"scanning", new[]{"Scanning…","Сканирование…","正在扫描…","Analizando…","Scansione…","Analyse…","Scanne…","검사 중…"}},
            {"scan_done", new[]{"Scanned in {0:0.0} s","Просканировано за {0:0.0} с","扫描用时 {0:0.0} 秒","Analizado en {0:0.0} s","Scansione in {0:0.0} s","Analysé en {0:0.0} s","Gescannt in {0:0.0} s","{0:0.0}초 만에 검사 완료"}},
            {"cancelled", new[]{"Scan stopped – partial result","Сканирование остановлено – частичный результат","扫描已停止 – 部分结果","Análisis detenido: resultado parcial","Scansione interrotta: risultato parziale","Analyse arrêtée – résultat partiel","Scan gestoppt – Teilergebnis","검사 중지됨 – 일부 결과"}},
            {"denied", new[]{"no access: {0}","нет доступа: {0}","无法访问：{0}","sin acceso: {0}","senza accesso: {0}","accès refusé : {0}","kein Zugriff: {0}","접근 불가: {0}"}},
            {"hint", new[]{"Click a sector – go deeper · click the center – go up · double-click – open file · mouse wheel – number of rings · right mouse button – more options",
                           "Клик по сектору – вглубь · клик по центру – вверх · двойной клик – открыть файл · колесо мыши – число колец · правая кнопка мыши – дополнительные параметры",
                           "单击扇区 – 深入 · 单击中心 – 返回上级 · 双击 – 打开文件 · 鼠标滚轮 – 层数 · 鼠标右键 – 更多选项",
                           "Clic en un sector – entrar · clic en el centro – subir · doble clic – abrir archivo · rueda del ratón – número de anillos · botón derecho – más opciones",
                           "Clic su un settore – entra · clic al centro – sali · doppio clic – apri file · rotella del mouse – numero di anelli · tasto destro – altre opzioni",
                           "Clic sur un secteur – descendre · clic au centre – remonter · double-clic – ouvrir le fichier · molette – nombre d'anneaux · clic droit – plus d'options",
                           "Sektor anklicken – tiefer · Mitte – nach oben · Doppelklick – Datei öffnen · Mausrad – Anzahl der Ringe · rechte Maustaste – weitere Optionen",
                           "섹터 클릭 – 하위로 · 가운데 클릭 – 상위로 · 더블 클릭 – 파일 열기 · 마우스 휠 – 링 개수 · 마우스 오른쪽 버튼 – 추가 옵션"}},
            {"q_pc", new[]{"This PC","Мой компьютер","此电脑","Este equipo","Questo PC","Ce PC","Dieser PC","내 PC"}},
            {"q_apps", new[]{"Programs and Features (install / uninstall)","Установка и удаление программ","程序和功能（安装/卸载）","Programas y características (instalar / desinstalar)","Programmi e funzionalità (installa / disinstalla)","Programmes et fonctionnalités (installer / désinstaller)","Programme und Features (installieren / deinstallieren)","프로그램 및 기능 (설치 / 제거)"}},
            {"q_mgmt", new[]{"Computer Management","Управление компьютером","计算机管理","Administración de equipos","Gestione computer","Gestion de l'ordinateur","Computerverwaltung","컴퓨터 관리"}},
            {"q_bin", new[]{"Recycle Bin","Корзина","回收站","Papelera de reciclaje","Cestino","Corbeille","Papierkorb","휴지통"}},
            {"theme_light", new[]{"Light theme","Светлая тема","浅色主题","Tema claro","Tema chiaro","Thème clair","Helles Design","밝은 테마"}},
            {"theme_dark", new[]{"Dark theme","Тёмная тема","深色主题","Tema oscuro","Tema scuro","Thème sombre","Dunkles Design","어두운 테마"}},
            {"health", new[]{"Disk health (S.M.A.R.T.)","Состояние дисков (S.M.A.R.T.)","磁盘健康状况 (S.M.A.R.T.)","Estado de los discos (S.M.A.R.T.)","Stato dei dischi (S.M.A.R.T.)","État des disques (S.M.A.R.T.)","Datenträgerzustand (S.M.A.R.T.)","디스크 상태 (S.M.A.R.T.)"}},
            {"start_hint", new[]{"Choose a drive or folder","Выберите диск или папку","请选择驱动器或文件夹","Elija una unidad o carpeta","Scegli un'unità o una cartella","Choisissez un lecteur ou un dossier","Laufwerk oder Ordner wählen","드라이브 또는 폴더를 선택하세요"}},
            {"drop_hint", new[]{"or drag a folder onto this window","или перетащите папку в это окно","或将文件夹拖到此窗口","o arrastre una carpeta a esta ventana","o trascina una cartella in questa finestra","ou glissez un dossier dans cette fenêtre","oder Ordner in dieses Fenster ziehen","또는 폴더를 이 창으로 끌어다 놓으세요"}},
            {"up_hint", new[]{"▲ up","▲ вверх","▲ 上级","▲ subir","▲ su","▲ remonter","▲ hoch","▲ 위로"}},

            // ---------- context menu ----------
            {"m_open", new[]{"Open","Открыть","打开","Abrir","Apri","Ouvrir","Öffnen","열기"}},
            {"m_goto", new[]{"Go into this folder","Перейти в эту папку","进入此文件夹","Entrar en esta carpeta","Entra in questa cartella","Entrer dans ce dossier","In diesen Ordner wechseln","이 폴더로 이동"}},
            {"m_explorer", new[]{"Show in Explorer","Показать в Проводнике","在资源管理器中显示","Mostrar en el Explorador","Mostra in Esplora risorse","Afficher dans l'Explorateur","Im Explorer anzeigen","탐색기에서 보기"}},
            {"m_cmd", new[]{"Command prompt here","Командная строка здесь","在此处打开命令提示符","Símbolo del sistema aquí","Prompt dei comandi qui","Invite de commandes ici","Eingabeaufforderung hier","여기서 명령 프롬프트 열기"}},
            {"m_copypath", new[]{"Copy path","Копировать путь","复制路径","Copiar ruta","Copia percorso","Copier le chemin","Pfad kopieren","경로 복사"}},
            {"m_copyto", new[]{"Copy to…","Копировать в…","复制到…","Copiar a…","Copia in…","Copier vers…","Kopieren nach…","다른 위치로 복사…"}},
            {"m_moveto", new[]{"Move to…","Переместить в…","移动到…","Mover a…","Sposta in…","Déplacer vers…","Verschieben nach…","다른 위치로 이동…"}},
            {"m_rename", new[]{"Rename…","Переименовать…","重命名…","Cambiar nombre…","Rinomina…","Renommer…","Umbenennen…","이름 바꾸기…"}},
            {"m_recycle", new[]{"Delete to Recycle Bin","Удалить в корзину","删除到回收站","Eliminar a la papelera","Elimina nel Cestino","Supprimer vers la corbeille","In den Papierkorb löschen","휴지통으로 삭제"}},
            {"m_delete", new[]{"Delete permanently…","Удалить навсегда…","永久删除…","Eliminar permanentemente…","Elimina definitivamente…","Supprimer définitivement…","Endgültig löschen…","영구 삭제…"}},
            {"m_rescan", new[]{"Rescan this folder","Пересканировать эту папку","重新扫描此文件夹","Volver a analizar esta carpeta","Rianalizza questa cartella","Réanalyser ce dossier","Diesen Ordner neu scannen","이 폴더 다시 검사"}},
            {"m_largest", new[]{"Largest files inside…","Крупнейшие файлы внутри…","其中最大的文件…","Archivos más grandes dentro…","File più grandi all'interno…","Plus gros fichiers à l'intérieur…","Größte Dateien darin…","내부의 가장 큰 파일…"}},
            {"m_types", new[]{"File types statistics…","Статистика по типам файлов…","文件类型统计…","Estadísticas por tipo…","Statistiche per tipo di file…","Statistiques par type…","Statistik nach Dateityp…","파일 형식 통계…"}},
            {"m_hash", new[]{"SHA-256 checksum","Контрольная сумма SHA-256","SHA-256 校验和","Suma de comprobación SHA-256","Checksum SHA-256","Somme de contrôle SHA-256","SHA-256-Prüfsumme","SHA-256 체크섬"}},
            {"m_export", new[]{"Export report (CSV)…","Экспорт отчёта (CSV)…","导出报告 (CSV)…","Exportar informe (CSV)…","Esporta report (CSV)…","Exporter un rapport (CSV)…","Bericht exportieren (CSV)…","보고서 내보내기 (CSV)…"}},
            {"m_props", new[]{"Properties","Свойства","属性","Propiedades","Proprietà","Propriétés","Eigenschaften","속성"}},
            {"m_scan", new[]{"Scan","Сканировать","扫描","Analizar","Analizza","Analyser","Scannen","검사"}},
            {"m_health", new[]{"Disk health (S.M.A.R.T.)…","Состояние диска (S.M.A.R.T.)…","磁盘健康状况 (S.M.A.R.T.)…","Estado del disco (S.M.A.R.T.)…","Stato del disco (S.M.A.R.T.)…","État du disque (S.M.A.R.T.)…","Datenträgerzustand (S.M.A.R.T.)…","디스크 상태 (S.M.A.R.T.)…"}},

            // ---------- disk health ----------
            {"h_title", new[]{"Disk health","Состояние дисков","磁盘健康状况","Estado de los discos","Stato dei dischi","État des disques","Datenträgerzustand","디스크 상태"}},
            {"h_loading", new[]{"Reading disk data…","Чтение данных дисков…","正在读取磁盘数据…","Leyendo datos de los discos…","Lettura dei dati dei dischi…","Lecture des données des disques…","Lese Datenträgerdaten…","디스크 정보를 읽는 중…"}},
            {"h_none", new[]{"No physical disks found.","Физические диски не найдены.","未找到物理磁盘。","No se encontraron discos físicos.","Nessun disco fisico trovato.","Aucun disque physique trouvé.","Keine physischen Datenträger gefunden.","물리 디스크를 찾을 수 없습니다."}},
            {"h_disk", new[]{"Disk {0}","Диск {0}","磁盘 {0}","Disco {0}","Disco {0}","Disque {0}","Datenträger {0}","디스크 {0}"}},
            {"h_good", new[]{"Good","Хорошо","良好","Bueno","Buono","Bon","Gut","양호"}},
            {"h_caution", new[]{"Caution","Внимание","警告","Precaución","Attenzione","Prudence","Vorsicht","주의"}},
            {"h_bad", new[]{"Bad","Плохо","不良","Malo","Critico","Mauvais","Schlecht","나쁨"}},
            {"h_unknown", new[]{"Unknown","Неизвестно","未知","Desconocido","Sconosciuto","Inconnu","Unbekannt","알 수 없음"}},
            {"h_status", new[]{"HEALTH STATUS","ТЕХСОСТОЯНИЕ","健康状态","ESTADO","STATO DI SALUTE","ÉTAT DE SANTÉ","ZUSTAND","상태"}},
            {"h_temp", new[]{"TEMPERATURE","ТЕМПЕРАТУРА","温度","TEMPERATURA","TEMPERATURA","TEMPÉRATURE","TEMPERATUR","온도"}},
            {"h_life", new[]{"Remaining life","Остаток ресурса","剩余寿命","Vida restante","Vita residua","Durée de vie restante","Restlebensdauer","남은 수명"}},
            {"h_serial", new[]{"Serial number","Серийный номер","序列号","Número de serie","Numero di serie","Numéro de série","Seriennummer","일련 번호"}},
            {"h_fw", new[]{"Firmware","Прошивка","固件","Firmware","Firmware","Micrologiciel","Firmware","펌웨어"}},
            {"h_iface", new[]{"Interface","Интерфейс","接口","Interfaz","Interfaccia","Interface","Schnittstelle","인터페이스"}},
            {"h_type", new[]{"Type","Тип","类型","Tipo","Tipo","Type","Typ","유형"}},
            {"h_capacity", new[]{"Capacity","Объём","容量","Capacidad","Capacità","Capacité","Kapazität","용량"}},
            {"h_letters", new[]{"Volumes","Тома","卷","Volúmenes","Volumi","Volumes","Volumes","볼륨"}},
            {"h_hours", new[]{"Power-on time","Время работы","通电时间","Tiempo encendido","Ore di accensione","Durée de fonctionnement","Betriebsstunden","사용 시간"}},
            {"h_hours_fmt", new[]{"{0} h  ({1} days)","{0} ч  ({1} дн.)","{0} 小时（{1} 天）","{0} h  ({1} días)","{0} h  ({1} giorni)","{0} h  ({1} jours)","{0} h  ({1} Tage)","{0}시간 ({1}일)"}},
            {"h_cycles", new[]{"Power-on count","Число включений","通电次数","Encendidos","Accensioni","Mises sous tension","Einschaltvorgänge","전원 켜짐 횟수"}},
            {"h_read", new[]{"Total host reads","Всего прочитано","主机读取总量","Total leído","Totale letto","Total lu","Insgesamt gelesen","총 읽기"}},
            {"h_written", new[]{"Total host writes","Всего записано","主机写入总量","Total escrito","Totale scritto","Total écrit","Insgesamt geschrieben","총 쓰기"}},
            {"h_unsafe", new[]{"Unsafe shutdowns","Аварийных выключений","异常关机次数","Apagados inesperados","Spegnimenti non sicuri","Arrêts non sécurisés","Unsichere Abschaltungen","비정상 종료"}},
            {"h_media_err", new[]{"Media errors","Ошибок носителя","介质错误","Errores de medio","Errori del supporto","Erreurs du support","Medienfehler","미디어 오류"}},
            {"h_attrs", new[]{"S.M.A.R.T. ATTRIBUTES","АТРИБУТЫ S.M.A.R.T.","S.M.A.R.T. 属性","ATRIBUTOS S.M.A.R.T.","ATTRIBUTI S.M.A.R.T.","ATTRIBUTS S.M.A.R.T.","S.M.A.R.T.-ATTRIBUTE","S.M.A.R.T. 특성"}},
            {"h_nvme_log", new[]{"NVMe HEALTH LOG","ЖУРНАЛ СОСТОЯНИЯ NVMe","NVMe 健康日志","REGISTRO DE ESTADO NVMe","REGISTRO DI STATO NVMe","JOURNAL D'ÉTAT NVMe","NVMe-ZUSTANDSPROTOKOLL","NVMe 상태 로그"}},
            {"h_col_attr", new[]{"Attribute","Атрибут","属性","Atributo","Attributo","Attribut","Attribut","특성"}},
            {"h_col_value", new[]{"Value","Значение","值","Valor","Valore","Valeur","Wert","값"}},
            {"h_col_cur", new[]{"Current","Текущее","当前值","Actual","Attuale","Actuel","Aktuell","현재"}},
            {"h_col_worst", new[]{"Worst","Наихудшее","最差值","Peor","Peggiore","Pire","Schlechtester","최악"}},
            {"h_col_thr", new[]{"Threshold","Порог","阈值","Umbral","Soglia","Seuil","Schwelle","임계값"}},
            {"h_col_raw", new[]{"Raw value","Сырое значение","原始值","Valor bruto","Valore grezzo","Valeur brute","Rohwert","원시 값"}},
            {"h_need_admin", new[]{
                "Windows lets only administrators read S.M.A.R.T. data of this disk.\nPress \"Restart as administrator\" at the top right.",
                "Windows разрешает читать S.M.A.R.T. этого диска только администраторам.\nНажмите «Перезапуск от администратора» вверху справа.",
                "Windows 仅允许管理员读取此磁盘的 S.M.A.R.T. 数据。\n请点击右上角的“以管理员身份重启”。",
                "Windows solo permite a los administradores leer los datos S.M.A.R.T. de este disco.\nPulse «Reiniciar como administrador» arriba a la derecha.",
                "Windows consente solo agli amministratori di leggere i dati S.M.A.R.T. di questo disco.\nPremi «Riavvia come amministratore» in alto a destra.",
                "Windows ne permet qu'aux administrateurs de lire les données S.M.A.R.T. de ce disque.\nCliquez sur « Redémarrer en administrateur » en haut à droite.",
                "Windows erlaubt nur Administratoren, die S.M.A.R.T.-Daten dieses Datenträgers zu lesen.\nKlicken Sie oben rechts auf „Als Administrator neu starten“.",
                "Windows에서는 관리자만 이 디스크의 S.M.A.R.T. 정보를 읽을 수 있습니다.\n오른쪽 위의 '관리자로 다시 시작'을 누르세요."}},
            {"h_na", new[]{
                "S.M.A.R.T. is not available for this device (RAM disk, virtual disk, RAID or some USB adapters).",
                "S.M.A.R.T. недоступен для этого устройства (RAM-диск, виртуальный диск, RAID или некоторые USB-адаптеры).",
                "此设备不支持 S.M.A.R.T.（内存盘、虚拟磁盘、RAID 或部分 USB 转接器）。",
                "S.M.A.R.T. no está disponible para este dispositivo (disco RAM, disco virtual, RAID o algunos adaptadores USB).",
                "S.M.A.R.T. non è disponibile per questo dispositivo (disco RAM, disco virtuale, RAID o alcuni adattatori USB).",
                "S.M.A.R.T. n'est pas disponible pour cet appareil (disque RAM, disque virtuel, RAID ou certains adaptateurs USB).",
                "S.M.A.R.T. ist für dieses Gerät nicht verfügbar (RAM-Disk, virtueller Datenträger, RAID oder manche USB-Adapter).",
                "이 장치에서는 S.M.A.R.T.를 사용할 수 없습니다 (RAM 디스크, 가상 디스크, RAID 또는 일부 USB 어댑터)."}},
            {"h_admin_btn", new[]{"Restart as administrator","Перезапуск от администратора","以管理员身份重启","Reiniciar como administrador","Riavvia come amministratore","Redémarrer en administrateur","Als Administrator neu starten","관리자로 다시 시작"}},
            {"h_refresh", new[]{"Refresh (F5)","Обновить (F5)","刷新 (F5)","Actualizar (F5)","Aggiorna (F5)","Actualiser (F5)","Aktualisieren (F5)","새로 고침 (F5)"}},

            // ---------- dialogs ----------
            {"confirm_delete", new[]{
                "Permanently delete this item?\n\n{0}\n\nIt will NOT go to the Recycle Bin. This cannot be undone.",
                "Удалить навсегда?\n\n{0}\n\nОбъект НЕ попадёт в корзину. Отменить будет невозможно.",
                "永久删除此项目？\n\n{0}\n\n它不会进入回收站，且无法撤销。",
                "¿Eliminar permanentemente?\n\n{0}\n\nNO irá a la papelera. No se puede deshacer.",
                "Eliminare definitivamente?\n\n{0}\n\nNON andrà nel Cestino. Operazione irreversibile.",
                "Supprimer définitivement ?\n\n{0}\n\nL'élément n'ira PAS dans la corbeille. Action irréversible.",
                "Endgültig löschen?\n\n{0}\n\nDas Element kommt NICHT in den Papierkorb. Nicht rückgängig zu machen.","이 항목을 영구 삭제할까요?\n\n{0}\n\n휴지통으로 이동하지 않으며 되돌릴 수 없습니다."}},
            {"protected", new[]{
                "This is a system or protected location. ScanKet will not delete, move or rename it:\n\n{0}",
                "Это системное или защищённое расположение. ScanKet не будет его удалять, перемещать или переименовывать:\n\n{0}",
                "这是系统或受保护的位置。ScanKet 不会删除、移动或重命名它：\n\n{0}",
                "Es una ubicación del sistema o protegida. ScanKet no la eliminará, moverá ni renombrará:\n\n{0}",
                "È una posizione di sistema o protetta. ScanKet non la eliminerà, sposterà o rinominerà:\n\n{0}",
                "Emplacement système ou protégé. ScanKet ne le supprimera, ne le déplacera ni ne le renommera :\n\n{0}",
                "System- oder geschützter Ort. ScanKet wird ihn nicht löschen, verschieben oder umbenennen:\n\n{0}","시스템 또는 보호된 위치입니다. ScanKet은 이 항목을 삭제, 이동하거나 이름을 바꾸지 않습니다:\n\n{0}"}},
            {"new_name", new[]{"New name:","Новое имя:","新名称：","Nuevo nombre:","Nuovo nome:","Nouveau nom :","Neuer Name:","새 이름:"}},
            {"bad_name", new[]{"The name contains invalid characters.","Имя содержит недопустимые символы.","名称包含无效字符。","El nombre contiene caracteres no válidos.","Il nome contiene caratteri non validi.","Le nom contient des caractères non valides.","Der Name enthält ungültige Zeichen.","이름에 사용할 수 없는 문자가 있습니다."}},
            {"ok", new[]{"OK","ОК","确定","Aceptar","OK","OK","OK","확인"}},
            {"cancel", new[]{"Cancel","Отмена","取消","Cancelar","Annulla","Annuler","Abbrechen","취소"}},
            {"yes", new[]{"Yes","Да","是","Sí","Sì","Oui","Ja","예"}},
            {"no", new[]{"No","Нет","否","No","No","Non","Nein","아니요"}},
            {"close", new[]{"Close","Закрыть","关闭","Cerrar","Chiudi","Fermer","Schließen","닫기"}},
            {"copy", new[]{"Copy","Копировать","复制","Copiar","Copia","Copier","Kopieren","복사"}},
            {"copied", new[]{"Copied to clipboard","Скопировано в буфер обмена","已复制到剪贴板","Copiado al portapapeles","Copiato negli appunti","Copié dans le presse-papiers","In die Zwischenablage kopiert","클립보드에 복사됨"}},
            {"calc", new[]{"Calculating…","Вычисление…","正在计算…","Calculando…","Calcolo…","Calcul…","Berechne…","계산 중…"}},
            {"done_op", new[]{"Done: {0}","Готово: {0}","完成：{0}","Hecho: {0}","Fatto: {0}","Terminé : {0}","Fertig: {0}","완료: {0}"}},
            {"refresh_hint", new[]{"Press F5 to refresh the chart","Нажмите F5, чтобы обновить диаграмму","按 F5 刷新图表","Pulse F5 para actualizar","Premi F5 per aggiornare","Appuyez sur F5 pour actualiser","F5 drücken zum Aktualisieren","F5 키를 눌러 차트를 새로 고치세요"}},
            {"error", new[]{"Error","Ошибка","错误","Error","Errore","Erreur","Fehler","오류"}},
            {"admin", new[]{"Restart as administrator (to see protected folders)","Перезапуск от имени администратора (чтобы видеть защищённые папки)","以管理员身份重启（查看受保护的文件夹）","Reiniciar como administrador (ver carpetas protegidas)","Riavvia come amministratore (cartelle protette)","Redémarrer en administrateur (dossiers protégés)","Als Administrator neu starten (geschützte Ordner)","관리자 권한으로 다시 시작 (보호된 폴더 보기)"}},
            {"language", new[]{"Language","Язык","语言","Idioma","Lingua","Langue","Sprache","언어"}},
            {"about", new[]{"About","О программе","关于","Acerca de","Informazioni","À propos","Über","프로그램 정보"}},
            {"about_text", new[]{
                "ScanKet {0}\nDisk space analyzer.\n\n• Sunburst chart of used space with drill-down into folders\n• File operations: open, copy, move, rename, delete, SHA256, CSV report\n• Disk health (S.M.A.R.T.): status, temperature, SSD wear\n• Cleanup of temporary files, caches and broken registry entries\n• HDD defragmentation with a drive map, SSD optimization (TRIM)\n• Drive performance test: read/write speed (MB/s), IOPS, latency\n• Any file system Windows can mount: NTFS, FAT, exFAT, ReFS, CDFS, UDF\n\n© 2026 Igor Ketov. All rights reserved.\nThis software is protected by copyright laws and international treaties, including the Berne Convention and the WIPO Copyright Treaty. Unauthorized reproduction, modification or distribution of this program or any part of it is prohibited.",
                "ScanKet {0}\nАнализатор дискового пространства.\n\n• Круговая диаграмма занятого места с переходом вглубь папок\n• Операции с файлами: открыть, копировать, переместить, переименовать, удалить, SHA256, отчёт CSV\n• Состояние дисков (S.M.A.R.T.): техсостояние, температура, износ SSD\n• Очистка временных файлов, кэша и ошибочных записей реестра\n• Дефрагментация HDD с картой диска, оптимизация SSD (TRIM)\n• Производительность дисков: скорость чтения/записи, IOPS, задержка\n• Любые файловые системы Windows: NTFS, FAT, exFAT, ReFS, CDFS, UDF\n\n© 2026 Игорь Кетов. Все права защищены.\nПрограмма охраняется законами об авторском праве и международными договорами, включая Бернскую конвенцию и Договор ВОИС по авторскому праву. Незаконное воспроизведение, изменение или распространение программы или её частей запрещено.",
                "ScanKet {0}\n磁盘空间分析器。\n\n• 已用空间旭日图，可逐层深入文件夹\n• 文件操作：打开、复制、移动、重命名、删除、SHA256、CSV 报告\n• 磁盘健康 (S.M.A.R.T.)：状态、温度、SSD 磨损\n• 清理临时文件、缓存和无效注册表项\n• 带磁盘图的 HDD 碎片整理，SSD 优化 (TRIM)\n• 磁盘性能测试：读写速度、IOPS、延迟\n• 支持 Windows 可挂载的任何文件系统：NTFS、FAT、exFAT、ReFS、CDFS、UDF\n\n© 2026 Igor Ketov。保留所有权利。\n本软件受著作权法及国际条约（包括《伯尔尼公约》和《世界知识产权组织版权条约》）保护。禁止未经授权复制、修改或分发本程序或其任何部分。",
                "ScanKet {0}\nAnalizador de espacio en disco.\n\n• Gráfico solar del espacio usado con navegación por carpetas\n• Operaciones: abrir, copiar, mover, renombrar, eliminar, SHA256, informe CSV\n• Salud del disco (S.M.A.R.T.): estado, temperatura, desgaste del SSD\n• Limpieza de temporales, cachés y entradas rotas del registro\n• Desfragmentación de HDD con mapa, optimización de SSD (TRIM)\n• Rendimiento de unidades: velocidad de lectura/escritura, IOPS, latencia\n• Cualquier sistema de archivos de Windows: NTFS, FAT, exFAT, ReFS, CDFS, UDF\n\n© 2026 Igor Ketov. Todos los derechos reservados.\nEste programa está protegido por las leyes de derechos de autor y los tratados internacionales, incluidos el Convenio de Berna y el Tratado de la OMPI sobre Derecho de Autor. Se prohíbe la reproducción, modificación o distribución no autorizadas del programa o de cualquier parte de él.",
                "ScanKet {0}\nAnalizzatore di spazio su disco.\n\n• Grafico sunburst dello spazio usato con navigazione nelle cartelle\n• Operazioni sui file: apri, copia, sposta, rinomina, elimina, SHA256, report CSV\n• Salute del disco (S.M.A.R.T.): stato, temperatura, usura SSD\n• Pulizia di file temporanei, cache e voci di registro non valide\n• Deframmentazione HDD con mappa, ottimizzazione SSD (TRIM)\n• Prestazioni delle unità: velocità di lettura/scrittura, IOPS, latenza\n• Qualsiasi file system di Windows: NTFS, FAT, exFAT, ReFS, CDFS, UDF\n\n© 2026 Igor Ketov. Tutti i diritti riservati.\nQuesto programma è tutelato dalle leggi sul diritto d'autore e dai trattati internazionali, tra cui la Convenzione di Berna e il Trattato OMPI sul diritto d'autore. Sono vietate la riproduzione, la modifica o la distribuzione non autorizzate del programma o di sue parti.",
                "ScanKet {0}\nAnalyseur d'espace disque.\n\n• Diagramme solaire de l'espace occupé, navigation dans les dossiers\n• Opérations : ouvrir, copier, déplacer, renommer, supprimer, SHA256, rapport CSV\n• Santé des disques (S.M.A.R.T.) : état, température, usure SSD\n• Nettoyage des fichiers temporaires, caches et entrées de registre cassées\n• Défragmentation HDD avec carte, optimisation SSD (TRIM)\n• Performances des lecteurs : vitesse de lecture/écriture, IOPS, latence\n• Tout système de fichiers monté par Windows : NTFS, FAT, exFAT, ReFS, CDFS, UDF\n\n© 2026 Igor Ketov. Tous droits réservés.\nCe programme est protégé par le droit d'auteur et les traités internationaux, notamment la Convention de Berne et le Traité de l'OMPI sur le droit d'auteur. Toute reproduction, modification ou diffusion non autorisée du programme ou d'une partie de celui-ci est interdite.",
                "ScanKet {0}\nSpeicherplatz-Analyse.\n\n• Sunburst-Diagramm des belegten Platzes mit Ordnernavigation\n• Dateiaktionen: öffnen, kopieren, verschieben, umbenennen, löschen, SHA256, CSV-Bericht\n• Laufwerkszustand (S.M.A.R.T.): Status, Temperatur, SSD-Verschleiß\n• Bereinigung temporärer Dateien, Caches und defekter Registry-Einträge\n• HDD-Defragmentierung mit Laufwerkskarte, SSD-Optimierung (TRIM)\n• Laufwerksleistung: Lese-/Schreibgeschwindigkeit, IOPS, Latenz\n• Jedes Dateisystem, das Windows einbindet: NTFS, FAT, exFAT, ReFS, CDFS, UDF\n\n© 2026 Igor Ketov. Alle Rechte vorbehalten.\nDieses Programm ist durch Urheberrechtsgesetze und internationale Verträge geschützt, darunter die Berner Übereinkunft und der WIPO-Urheberrechtsvertrag. Unerlaubte Vervielfältigung, Änderung oder Verbreitung des Programms oder von Teilen davon ist verboten.",
                "ScanKet {0}\n디스크 공간 분석기.\n\n• 폴더 단위로 들어가 볼 수 있는 사용 공간 선버스트 차트\n• 파일 작업: 열기, 복사, 이동, 이름 바꾸기, 삭제, SHA256, CSV 보고서\n• 디스크 상태 (S.M.A.R.T.): 상태, 온도, SSD 마모\n• 임시 파일, 캐시, 잘못된 레지스트리 항목 정리\n• 드라이브 맵이 있는 HDD 조각 모음, SSD 최적화 (TRIM)\n• 드라이브 성능: 읽기/쓰기 속도, IOPS, 지연 시간\n• Windows가 마운트하는 모든 파일 시스템: NTFS, FAT, exFAT, ReFS, CDFS, UDF\n\n© 2026 Igor Ketov. 모든 권리 보유.\n이 소프트웨어는 베른 협약 및 WIPO 저작권 조약을 포함한 저작권법과 국제 조약의 보호를 받습니다. 프로그램 또는 그 일부의 무단 복제, 수정, 배포를 금지합니다."}},
            {"d_fixed", new[]{"Local disk","Локальный диск","本地磁盘","Disco local","Disco locale","Disque local","Lokaler Datenträger","로컬 디스크"}},
            {"d_removable", new[]{"Removable","Съёмный носитель","可移动磁盘","Extraíble","Rimovibile","Amovible","Wechseldatenträger","이동식 디스크"}},
            {"d_cd", new[]{"CD/DVD","CD/DVD","光盘","CD/DVD","CD/DVD","CD/DVD","CD/DVD","CD/DVD"}},
            {"d_net", new[]{"Network","Сетевой диск","网络驱动器","Red","Rete","Réseau","Netzwerk","네트워크 드라이브"}},
            {"d_ram", new[]{"RAM disk","RAM-диск","内存盘","Disco RAM","Disco RAM","Disque RAM","RAM-Disk","RAM 디스크"}},
            {"not_ready", new[]{"No media","Нет носителя","无介质","Sin medio","Nessun supporto","Aucun support","Kein Medium","미디어 없음"}},
            {"largest_title", new[]{"Largest files","Крупнейшие файлы","最大的文件","Archivos más grandes","File più grandi","Plus gros fichiers","Größte Dateien","가장 큰 파일"}},
            {"types_title", new[]{"File types","Типы файлов","文件类型","Tipos de archivo","Tipi di file","Types de fichiers","Dateitypen","파일 형식"}},
            {"col_name", new[]{"Name","Имя","名称","Nombre","Nome","Nom","Name","이름"}},
            {"col_size", new[]{"Size","Размер","大小","Tamaño","Dimensione","Taille","Größe","크기"}},
            {"col_path", new[]{"Path","Путь","路径","Ruta","Percorso","Chemin","Pfad","경로"}},
            {"col_ext", new[]{"Extension","Расширение","扩展名","Extensión","Estensione","Extension","Endung","확장자"}},
            {"col_count", new[]{"Count","Кол-во","数量","Cantidad","Numero","Nombre","Anzahl","개수"}},
            {"no_ext", new[]{"(no extension)","(без расширения)","(无扩展名)","(sin extensión)","(nessuna)","(sans extension)","(ohne Endung)","(확장자 없음)"}},
            {"csv_saved", new[]{"Report saved:\n{0}","Отчёт сохранён:\n{0}","报告已保存：\n{0}","Informe guardado:\n{0}","Report salvato:\n{0}","Rapport enregistré :\n{0}","Bericht gespeichert:\n{0}","보고서 저장됨:\n{0}"}},
            {"u_b", new[]{"B","Б","B","B","B","o","B","B"}},
            {"u_kb", new[]{"KB","КБ","KB","KB","KB","Ko","KB","KB"}},
            {"u_mb", new[]{"MB","МБ","MB","MB","MB","Mo","MB","MB"}},
            {"u_gb", new[]{"GB","ГБ","GB","GB","GB","Go","GB","GB"}},
            {"u_tb", new[]{"TB","ТБ","TB","TB","TB","To","TB","TB"}},

            // ---------- setup ----------
            {"s_title", new[]{"ScanKet Setup","Установка ScanKet","ScanKet 安装程序","Instalación de ScanKet","Installazione di ScanKet","Installation de ScanKet","ScanKet-Setup","ScanKet 설치"}},
            {"s_welcome", new[]{"Welcome! ScanKet shows what takes up space on your disks.","Добро пожаловать! ScanKet покажет, что занимает место на ваших дисках.","欢迎！ScanKet 会显示磁盘空间被什么占用。","¡Bienvenido! ScanKet muestra qué ocupa espacio en sus discos.","Benvenuto! ScanKet mostra cosa occupa spazio sui tuoi dischi.","Bienvenue ! ScanKet montre ce qui occupe l'espace de vos disques.","Willkommen! ScanKet zeigt, was auf Ihren Laufwerken Platz belegt.","환영합니다! ScanKet은 디스크 공간을 무엇이 차지하는지 보여 줍니다."}},
            {"s_lang", new[]{"Choose the interface language","Выберите язык интерфейса","选择界面语言","Elija el idioma de la interfaz","Scegli la lingua dell'interfaccia","Choisissez la langue de l'interface","Sprache der Oberfläche wählen","인터페이스 언어를 선택하세요"}},
            {"s_next", new[]{"Next","Далее","下一步","Siguiente","Avanti","Suivant","Weiter","다음"}},
            {"s_back", new[]{"Back","Назад","上一步","Atrás","Indietro","Précédent","Zurück","뒤로"}},
            {"s_install", new[]{"Install","Установить","安装","Instalar","Installa","Installer","Installieren","설치"}},
            {"s_finish", new[]{"Finish","Готово","完成","Finalizar","Fine","Terminer","Fertigstellen","마침"}},
            {"s_mode", new[]{"Installation type","Тип установки","安装类型","Tipo de instalación","Tipo di installazione","Type d'installation","Installationsart","설치 유형"}},
            {"s_normal", new[]{"Standard installation","Обычная установка","标准安装","Instalación estándar","Installazione standard","Installation standard","Standardinstallation","일반 설치"}},
            {"s_normal_d", new[]{
                "For the current user, no administrator rights needed. Start menu shortcut; uninstall from Apps / Programs and Features.",
                "Для текущего пользователя, права администратора не нужны. Ярлык в меню «Пуск», удаление через «Программы и компоненты».",
                "为当前用户安装，无需管理员权限。创建开始菜单快捷方式，可在“应用”/“程序和功能”中卸载。",
                "Para el usuario actual, sin permisos de administrador. Acceso en el menú Inicio; se desinstala desde Aplicaciones.",
                "Per l'utente corrente, senza diritti di amministratore. Collegamento nel menu Start; disinstallazione da App.",
                "Pour l'utilisateur actuel, sans droits administrateur. Raccourci dans le menu Démarrer ; désinstallation via Applications.",
                "Für den aktuellen Benutzer, ohne Administratorrechte. Startmenü-Verknüpfung; Deinstallation über Apps.","현재 사용자용, 관리자 권한이 필요 없습니다. 시작 메뉴 바로 가기를 만들고 '앱' / '프로그램 및 기능'에서 제거할 수 있습니다."}},
            {"s_portable", new[]{"Portable version","Портативная версия","便携版","Versión portátil","Versione portatile","Version portable","Portable Version","포터블 버전"}},
            {"s_portable_d", new[]{
                "Into any folder or USB stick. No registry entries – settings are stored next to the program.",
                "В любую папку или на флешку. Без записей в реестр – настройки хранятся рядом с программой.",
                "安装到任意文件夹或U盘。不写注册表--设置保存在程序旁边。",
                "En cualquier carpeta o memoria USB. Sin registro: la configuración se guarda junto al programa.",
                "In qualsiasi cartella o chiavetta USB. Nessuna voce di registro: le impostazioni restano accanto al programma.",
                "Dans n'importe quel dossier ou clé USB. Aucune entrée de registre : les paramètres restent à côté du programme.",
                "In einen beliebigen Ordner oder auf einen USB-Stick. Keine Registry-Einträge – Einstellungen liegen neben dem Programm.","원하는 폴더나 USB 메모리에 설치합니다. 레지스트리를 사용하지 않으며 설정은 프로그램 옆에 저장됩니다."}},
            {"s_folder", new[]{"Destination folder:","Папка установки:","安装文件夹：","Carpeta de destino:","Cartella di destinazione:","Dossier de destination :","Zielordner:","설치 폴더:"}},
            {"s_browse", new[]{"Browse…","Обзор…","浏览…","Examinar…","Sfoglia…","Parcourir…","Durchsuchen…","찾아보기…"}},
            {"s_desktop", new[]{"Create a desktop shortcut","Создать ярлык на рабочем столе","创建桌面快捷方式","Crear acceso directo en el escritorio","Crea collegamento sul desktop","Créer un raccourci sur le Bureau","Desktop-Verknüpfung erstellen","바탕 화면 바로 가기 만들기"}},
            {"s_startmenu", new[]{"Create a Start menu shortcut","Создать ярлык в меню «Пуск»","创建开始菜单快捷方式","Crear acceso directo en el menú Inicio","Crea collegamento nel menu Start","Créer un raccourci dans le menu Démarrer","Startmenü-Verknüpfung erstellen","시작 메뉴 바로 가기 만들기"}},
            {"s_offer", new[]{"Recommended software","Рекомендуемое ПО","推荐软件","Software recomendado","Software consigliato","Logiciel recommandé","Empfohlene Software","추천 소프트웨어"}},
            {"s_yandex", new[]{"Install Yandex Browser","Установить Яндекс Браузер","安装 Yandex 浏览器","Instalar Yandex Browser","Installa Yandex Browser","Installer Yandex Browser","Yandex Browser installieren","Yandex 브라우저 설치"}},
            {"s_yandex_d", new[]{
                "A fast browser with built-in protection. It is downloaded from the official Yandex server; its own installer starts after ScanKet is installed. Tick the box if you want to install it.",
                "Быстрый браузер со встроенной защитой. Загружается с официального сервера Яндекса; его установщик запустится после установки ScanKet. Поставьте галочку, если хотите его установить.",
                "一款内置防护的快速浏览器。将从 Yandex 官方服务器下载，并在 ScanKet 安装完成后启动其安装程序。如需安装，请勾选此项。",
                "Un navegador rápido con protección integrada. Se descarga del servidor oficial de Yandex y su instalador se abre tras instalar ScanKet. Marque la casilla si desea instalarlo.",
                "Un browser veloce con protezione integrata. Viene scaricato dal server ufficiale di Yandex e il suo installer si avvia dopo ScanKet. Metti la spunta se vuoi installarlo.",
                "Un navigateur rapide avec protection intégrée. Il est téléchargé depuis le serveur officiel de Yandex ; son installateur démarre après ScanKet. Cochez la case si vous souhaitez l'installer.",
                "Ein schneller Browser mit integriertem Schutz. Er wird vom offiziellen Yandex-Server geladen; sein Installer startet nach ScanKet. Haken setzen, wenn Sie ihn installieren möchten.","보호 기능이 내장된 빠른 브라우저입니다. Yandex 공식 서버에서 다운로드되며, ScanKet 설치 후 설치 프로그램이 실행됩니다. 설치하려면 확인란을 선택하세요."}},
            {"s_installing", new[]{"Installing…","Установка…","正在安装…","Instalando…","Installazione…","Installation…","Installiere…","설치 중…"}},
            {"s_done", new[]{"ScanKet is installed!","ScanKet установлен!","ScanKet 已安装！","¡ScanKet está instalado!","ScanKet è installato!","ScanKet est installé !","ScanKet ist installiert!","ScanKet이 설치되었습니다!"}},
            {"s_launch", new[]{"Launch ScanKet","Запустить ScanKet","启动 ScanKet","Iniciar ScanKet","Avvia ScanKet","Lancer ScanKet","ScanKet starten","ScanKet 실행"}},
            {"s_running", new[]{"ScanKet is running. Close it and press OK.","ScanKet запущен. Закройте его и нажмите ОК.","ScanKet 正在运行。请关闭后按确定。","ScanKet se está ejecutando. Ciérrelo y pulse Aceptar.","ScanKet è in esecuzione. Chiudilo e premi OK.","ScanKet est en cours d'exécution. Fermez-le puis cliquez sur OK.","ScanKet läuft. Bitte schließen und OK drücken.","ScanKet이 실행 중입니다. 종료한 후 확인을 누르세요."}},
            {"s_dl", new[]{"Downloading Yandex Browser…","Загрузка Яндекс Браузера…","正在下载 Yandex 浏览器…","Descargando Yandex Browser…","Download di Yandex Browser…","Téléchargement de Yandex Browser…","Lade Yandex Browser herunter…","Yandex 브라우저 다운로드 중…"}},
            {"s_dl_fail", new[]{
                "Yandex Browser could not be downloaded automatically, so its download page will open in your browser.",
                "Не удалось автоматически загрузить Яндекс Браузер – страница загрузки откроется в вашем браузере.",
                "无法自动下载 Yandex 浏览器，将在浏览器中打开其下载页面。",
                "No se pudo descargar Yandex Browser automáticamente; se abrirá su página de descarga.",
                "Impossibile scaricare Yandex Browser automaticamente: si aprirà la pagina di download.",
                "Impossible de télécharger Yandex Browser automatiquement ; sa page de téléchargement va s'ouvrir.",
                "Yandex Browser konnte nicht automatisch geladen werden; die Download-Seite wird geöffnet.","Yandex 브라우저를 자동으로 다운로드하지 못해 브라우저에서 다운로드 페이지를 엽니다."}},
            {"s_uninst_q", new[]{"Remove ScanKet from this computer?","Удалить ScanKet с этого компьютера?","要从此计算机移除 ScanKet 吗？","¿Quitar ScanKet de este equipo?","Rimuovere ScanKet da questo computer?","Supprimer ScanKet de cet ordinateur ?","ScanKet von diesem Computer entfernen?","이 컴퓨터에서 ScanKet을 제거할까요?"}},
            {"s_uninst_done", new[]{"ScanKet has been removed.","ScanKet удалён.","ScanKet 已移除。","ScanKet se ha eliminado.","ScanKet è stato rimosso.","ScanKet a été supprimé.","ScanKet wurde entfernt.","ScanKet이 제거되었습니다."}},
            {"s_fail", new[]{"Installation failed:\n{0}","Ошибка установки:\n{0}","安装失败：\n{0}","Error de instalación:\n{0}","Installazione non riuscita:\n{0}","Échec de l'installation :\n{0}","Installation fehlgeschlagen:\n{0}","설치 실패:\n{0}"}},
            {"s_net", new[]{"Requires .NET Framework 4.0 or newer (built into Windows 8–11).","Нужен .NET Framework 4.0 или новее (встроен в Windows 8–11).","需要 .NET Framework 4.0 或更高版本（Windows 8–11 已内置）。","Requiere .NET Framework 4.0 o superior (incluido en Windows 8–11).","Richiede .NET Framework 4.0 o successivo (incluso in Windows 8–11).","Nécessite .NET Framework 4.0 ou plus récent (inclus dans Windows 8–11).","Benötigt .NET Framework 4.0 oder neuer (in Windows 8–11 enthalten).",".NET Framework 4.0 이상이 필요합니다 (Windows 8-11에는 기본 포함)."}},
        };
    }
}
