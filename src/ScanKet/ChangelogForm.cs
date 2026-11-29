// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScanKet
{
    /// <summary>"Version history" window opened from About: what changed from version to version.</summary>
    public class ChangelogForm : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        readonly RichTextBox box;

        public ChangelogForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Hide;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(680), Theme.S(560));

            box = new RichTextBox
            {
                ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Text,
                ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false, TabStop = false, Cursor = Cursors.Arrow
            };
            box.SetBounds(Theme.S(26), Theme.S(66), ClientSize.Width - Theme.S(52), ClientSize.Height - Theme.S(66) - Theme.S(72));
            Fill();
            var ok = new NeonButton { Text = Lang.T("ok"), Primary = true, Accent = Theme.Cyan, DialogResult = DialogResult.OK };
            ok.SetBounds(ClientSize.Width - Theme.S(26) - Theme.S(124), ClientSize.Height - Theme.S(54), Theme.S(124), Theme.S(38));
            Controls.Add(box); Controls.Add(ok);
            NeonScroll.Attach(box);
            AcceptButton = ok; CancelButton = ok;
        }

        void Fill()
        {
            var head = Theme.Font(12f, true);
            var date = Theme.Font(9f);
            var text = Theme.Font(10f);
            foreach (var v in Changelog.Versions)
            {
                Add("ScanKet " + v.Version, head, v.Version == Program.Version ? Theme.Cyan : Theme.Pink);
                Add("   " + v.Date + (v.Version == Program.Version ? "  ·  " + Lang.T("ver_current") : "") + "\n", date, Theme.TextDim);
                foreach (var item in v.Items) Add("  •  " + Lang.Pick(item) + "\n", text, Theme.Text);
                Add("\n", text, Theme.Text);
            }
            box.Select(0, 0);
        }

        void Add(string s, Font f, Color c)
        {
            box.SelectionStart = box.TextLength;
            box.SelectionLength = 0;
            box.SelectionFont = f;
            box.SelectionColor = c;
            box.SelectionIndent = s.StartsWith("  •") ? Theme.S(6) : 0;
            box.SelectionHangingIndent = s.StartsWith("  •") ? Theme.S(18) : 0;
            box.AppendText(s);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            var r = ClientRectangle;
            using (var b = new LinearGradientBrush(r, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, r);
            using (var path = Theme.Round(new RectangleF(1.5f, 1.5f, r.Width - 3, r.Height - 3), Theme.Sf(10)))
                Theme.Glow(g, path, Theme.Cyan, 1.5f, 50);
            Theme.GlowText(g, Lang.T("ver_history"), Theme.Font(14f, true), Theme.Cyan, new PointF(Theme.Sf(26), Theme.Sf(18)), 90);
            var br = new RectangleF(box.Left - Theme.Sf(10), box.Top - Theme.Sf(8), box.Width + Theme.Sf(20), box.Height + Theme.Sf(16));
            using (var p = Theme.Round(br, Theme.Sf(8)))
            {
                using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.A(Theme.Cyan, 90), 1.2f)) g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>What changed in every version. Each item: en, ru, zh, es, it, fr, de, ko. Newest first.</summary>
    public static class Changelog
    {
        public class Entry { public string Version, Date; public string[][] Items; }

        public static readonly Entry[] Versions =
        {
            new Entry
            {
                Version = "1.3.1", Date = "2026-11-29",
                Items = new[]
                {
                    new[] { "New: \"What changed\" (Δ button). After every complete scan ScanKet keeps a small snapshot (folder sizes and files of 10 MB and more, only on this computer). Next time it shows which folders grew or shrank, by how much, and what is new or gone – right in the status bar and in a separate window.",
                            "Новое: «Что изменилось» (кнопка Δ). После каждого полного сканирования ScanKet сохраняет небольшой снимок (размеры папок и файлы от 10 МБ, только на этом компьютере). В следующий раз он показывает, какие папки выросли или уменьшились, на сколько, что появилось и что исчезло – сразу в строке состояния и в отдельном окне.",
                            "新增：“有何变化”（Δ 按钮）。每次完整扫描后 ScanKet 会保存一个小快照（文件夹大小和 10 MB 以上的文件，仅保存在本机）。下次扫描时会在状态栏和单独窗口中显示哪些文件夹变大或变小、变化多少、新增或消失了什么。",
                            "Nuevo: «Qué ha cambiado» (botón Δ). Tras cada análisis completo ScanKet guarda una pequeña instantánea (tamaños de carpetas y archivos de 10 MB o más, solo en este equipo). La próxima vez muestra qué carpetas crecieron o disminuyeron, cuánto y qué es nuevo o desapareció, en la barra de estado y en una ventana aparte.",
                            "Nuovo: «Cosa è cambiato» (pulsante Δ). Dopo ogni scansione completa ScanKet salva una piccola istantanea (dimensioni delle cartelle e file da 10 MB in su, solo su questo computer). La volta successiva mostra quali cartelle sono cresciute o diminuite, di quanto e cosa è nuovo o sparito, nella barra di stato e in una finestra a parte.",
                            "Nouveau : « Ce qui a changé » (bouton Δ). Après chaque analyse complète, ScanKet garde un petit instantané (tailles des dossiers et fichiers de 10 Mo et plus, uniquement sur cet ordinateur). La fois suivante, il montre quels dossiers ont grossi ou diminué, de combien, et ce qui est nouveau ou a disparu – dans la barre d'état et dans une fenêtre dédiée.",
                            "Neu: „Was hat sich geändert“ (Δ-Schaltfläche). Nach jedem vollständigen Scan speichert ScanKet einen kleinen Schnappschuss (Ordnergrößen und Dateien ab 10 MB, nur auf diesem Computer). Beim nächsten Mal zeigt es, welche Ordner gewachsen oder geschrumpft sind, um wie viel und was neu oder verschwunden ist – in der Statusleiste und in einem eigenen Fenster.",
                            "새 기능: \"무엇이 바뀌었나\"(Δ 버튼). 전체 검사 후 ScanKet이 작은 스냅샷(폴더 크기와 10MB 이상 파일, 이 컴퓨터에만 저장)을 보관합니다. 다음 검사 때 어떤 폴더가 얼마나 커지거나 작아졌는지, 무엇이 새로 생기거나 사라졌는지 상태 표시줄과 별도 창에서 보여 줍니다." },
                    new[] { "Two views: \"by folders\" (go deeper with a double click) and \"where exactly\" – the folders and big files that changed themselves. Compare with any of the last 20 snapshots, show a folder on the chart, export to CSV. Folder and drive menus: \"What changed here…\"; command line: ScanKet.exe /diff:D:\\. The toolbar groups are now separated by dividers.",
                            "Два вида: «по папкам» (двойной клик – глубже) и «где именно» – папки и большие файлы, которые изменились сами. Сравнение с любым из последних 20 снимков, переход к папке на диаграмме, выгрузка в CSV. В меню папки и диска – «Что изменилось здесь…», в командной строке – ScanKet.exe /diff:D:\\. Группы кнопок на панели теперь разделены.",
                            "两种视图：“按文件夹”（双击进入下一层）和“具体位置”– 自身发生变化的文件夹和大文件。可与最近 20 个快照中的任意一个对比，在图表中定位文件夹，导出 CSV。文件夹和磁盘菜单新增“此处有何变化…”，命令行：ScanKet.exe /diff:D:\\。工具栏按钮组之间新增分隔线。",
                            "Dos vistas: «por carpetas» (doble clic para bajar) y «dónde exactamente»: las carpetas y archivos grandes que cambiaron por sí mismos. Comparación con cualquiera de las últimas 20 instantáneas, ir a la carpeta en el gráfico, exportar a CSV. Menús de carpeta y unidad: «Qué cambió aquí…»; línea de comandos: ScanKet.exe /diff:D:\\. Los grupos de botones de la barra ahora están separados.",
                            "Due viste: «per cartelle» (doppio clic per scendere) e «dove esattamente»: le cartelle e i file grandi cambiati di per sé. Confronto con una qualsiasi delle ultime 20 istantanee, vai alla cartella nel grafico, esporta in CSV. Menu di cartella e unità: «Cosa è cambiato qui…»; riga di comando: ScanKet.exe /diff:D:\\. I gruppi di pulsanti della barra ora sono separati.",
                            "Deux vues : « par dossiers » (double-clic pour descendre) et « où exactement » – les dossiers et gros fichiers qui ont changé eux-mêmes. Comparaison avec l'un des 20 derniers instantanés, affichage du dossier sur le graphique, export CSV. Menus dossier et disque : « Ce qui a changé ici… » ; ligne de commande : ScanKet.exe /diff:D:\\. Les groupes de boutons de la barre sont désormais séparés.",
                            "Zwei Ansichten: „nach Ordnern“ (Doppelklick geht tiefer) und „wo genau“ – Ordner und große Dateien, die sich selbst geändert haben. Vergleich mit einem der letzten 20 Schnappschüsse, Ordner im Diagramm zeigen, CSV-Export. Ordner- und Laufwerksmenü: „Was hat sich hier geändert…“; Befehlszeile: ScanKet.exe /diff:D:\\. Die Schaltflächengruppen der Leiste sind jetzt durch Trennlinien getrennt.",
                            "두 가지 보기: \"폴더별\"(두 번 클릭하면 하위로)과 \"정확한 위치\" – 직접 바뀐 폴더와 큰 파일. 최근 스냅샷 20개 중 아무거나와 비교, 차트에서 폴더 보기, CSV 내보내기. 폴더 및 드라이브 메뉴에 \"여기서 바뀐 것…\", 명령줄 ScanKet.exe /diff:D:\\. 도구 모음 버튼 그룹 사이에 구분선이 추가되었습니다." }
                }
            },
            new Entry
            {
                Version = "1.3.0", Date = "2026-11-29",
                Items = new[]
                {
                    new[] { "New: \"Old files\" – finds files nobody opened or changed for 1, 2, 3, 4 or 5+ years and shows how much space each age takes. Filters by size and type; Windows, programs and system files are skipped.",
                            "Новое: «Старые файлы» – находит файлы, которые не открывали и не меняли 1, 2, 3, 4 или 5+ лет, и показывает, сколько места занимает каждый возраст. Фильтры по размеру и типу; Windows, программы и системные файлы пропускаются.",
                            "新增：“旧文件” – 查找 1、2、3、4 或 5 年以上无人打开或修改的文件，并显示每个时长占用的空间。可按大小和类型筛选；跳过 Windows、程序和系统文件。",
                            "Nuevo: «Archivos antiguos» – encuentra archivos que nadie abrió ni modificó en 1, 2, 3, 4 o 5+ años y muestra cuánto espacio ocupa cada antigüedad. Filtros por tamaño y tipo; se omiten Windows, programas y archivos de sistema.",
                            "Nuovo: «File vecchi» – trova i file che nessuno ha aperto o modificato da 1, 2, 3, 4 o 5+ anni e mostra quanto spazio occupa ogni età. Filtri per dimensione e tipo; Windows, programmi e file di sistema vengono saltati.",
                            "Nouveau : « Anciens fichiers » – trouve les fichiers que personne n'a ouverts ni modifiés depuis 1, 2, 3, 4 ou 5+ ans et montre la place occupée par chaque âge. Filtres par taille et type ; Windows, programmes et fichiers système sont ignorés.",
                            "Neu: „Alte Dateien“ – findet Dateien, die seit 1, 2, 3, 4 oder 5+ Jahren niemand geöffnet oder geändert hat, und zeigt, wie viel Platz jedes Alter belegt. Filter nach Größe und Typ; Windows, Programme und Systemdateien werden übersprungen.",
                            "새 기능: \"오래된 파일\" – 1, 2, 3, 4 또는 5년 이상 아무도 열거나 수정하지 않은 파일을 찾고 기간별 사용 공간을 보여 줍니다. 크기와 유형으로 필터링하며 Windows, 프로그램, 시스템 파일은 건너뜁니다." },
                    new[] { "Archive them to another drive: \"Copy to archive\" (a backup) or \"Move to archive\" (frees the space). Every copy is checked byte by byte before the original is deleted, the folder structure and dates are kept, free space is checked first.",
                            "Архив на другой диск: «Скопировать в архив» (резервная копия) или «Перенести в архив» (освобождает место). Каждая копия побайтно сверяется до удаления оригинала, структура папок и даты сохраняются, свободное место проверяется заранее.",
                            "归档到其他磁盘：“复制到归档”（备份）或“移动到归档”（释放空间）。删除原文件前逐字节校验每个副本，保留目录结构和日期，并预先检查可用空间。",
                            "Archívelos en otra unidad: «Copiar al archivo» (copia de seguridad) o «Mover al archivo» (libera espacio). Cada copia se verifica byte a byte antes de borrar el original; se conservan carpetas y fechas y se comprueba antes el espacio libre.",
                            "Archiviali su un'altra unità: «Copia nell'archivio» (backup) o «Sposta nell'archivio» (libera spazio). Ogni copia è verificata byte per byte prima di eliminare l'originale; cartelle e date restano, lo spazio libero è controllato prima.",
                            "Archivage sur un autre disque : « Copier dans l'archive » (sauvegarde) ou « Déplacer vers l'archive » (libère la place). Chaque copie est vérifiée octet par octet avant la suppression de l'original ; arborescence et dates conservées, espace libre vérifié avant.",
                            "Archivieren auf ein anderes Laufwerk: „Ins Archiv kopieren“ (Sicherung) oder „Ins Archiv verschieben“ (schafft Platz). Jede Kopie wird vor dem Löschen des Originals Byte für Byte geprüft; Ordnerstruktur und Daten bleiben erhalten, freier Platz wird vorher geprüft.",
                            "다른 드라이브에 보관: \"보관함에 복사\"(백업) 또는 \"보관함으로 이동\"(공간 확보). 원본을 삭제하기 전에 모든 사본을 바이트 단위로 검증하고, 폴더 구조와 날짜를 유지하며, 여유 공간을 먼저 확인합니다." },
                    new[] { "Archive journal with undo: a move can be put back into the original folders, a copy can be removed from the archive. A button in the main window, \"Find old files here…\" in the folder and drive menus, and ScanKet.exe /old:D:\\ on the command line.",
                            "Журнал архива с отменой: перенос можно вернуть в исходные папки, копию – убрать из архива. Кнопка в главном окне, «Найти старые файлы здесь…» в меню папки и диска и ScanKet.exe /old:D:\\ в командной строке.",
                            "带撤销功能的归档日志：移动可放回原文件夹，复制可从归档中删除。主窗口新增按钮，文件夹和磁盘菜单中新增“在此查找旧文件…”，命令行支持 ScanKet.exe /old:D:\\。",
                            "Registro del archivo con deshacer: un movimiento se puede devolver a las carpetas originales y una copia se puede quitar del archivo. Botón en la ventana principal, «Buscar archivos antiguos aquí…» en los menús de carpeta y unidad y ScanKet.exe /old:D:\\ en la línea de comandos.",
                            "Registro archivio con annulla: uno spostamento può tornare nelle cartelle originali, una copia può essere tolta dall'archivio. Pulsante nella finestra principale, «Trova file vecchi qui…» nei menu di cartella e unità e ScanKet.exe /old:D:\\ da riga di comando.",
                            "Journal d'archive avec annulation : un déplacement peut être remis dans les dossiers d'origine, une copie retirée de l'archive. Bouton dans la fenêtre principale, « Rechercher les anciens fichiers ici… » dans les menus dossier et disque et ScanKet.exe /old:D:\\ en ligne de commande.",
                            "Archivprotokoll mit Rückgängig: Verschobenes kann in die Originalordner zurück, Kopien können aus dem Archiv entfernt werden. Schaltfläche im Hauptfenster, „Alte Dateien hier finden…“ in Ordner- und Laufwerksmenü und ScanKet.exe /old:D:\\ in der Befehlszeile.",
                            "실행 취소가 가능한 보관 기록: 이동한 파일은 원래 폴더로 되돌리고 복사본은 보관함에서 삭제할 수 있습니다. 메인 창 버튼, 폴더 및 드라이브 메뉴의 \"여기서 오래된 파일 찾기…\", 명령줄 ScanKet.exe /old:D:\\ 를 지원합니다." }
                }
            },
            new Entry
            {
                Version = "1.2.3", Date = "2026-11-29",
                Items = new[]
                {
                    new[] { "Fixed: ScanKet installed with the -Yandex installer could not be removed in \"Apps & features\" (\"The file is in use\"), because antivirus programs removed its uninstaller. The uninstaller is now always the clean one, without third-party offers.",
                            "Исправлено: ScanKet, установленный инсталлятором -Yandex, не удалялся через «Приложения и возможности» («Файл занят другой программой»), потому что антивирус убирал его деинсталлятор. Теперь деинсталлятор всегда чистый, без сторонних предложений.",
                            "已修复：通过 -Yandex 安装程序安装的 ScanKet 无法在“应用和功能”中卸载（“文件正被使用”），因为杀毒软件删除了其卸载程序。现在卸载程序始终是不含第三方推荐的干净版本。",
                            "Corregido: ScanKet instalado con el instalador -Yandex no se podía desinstalar en «Aplicaciones y características» («El archivo está en uso») porque el antivirus eliminaba su desinstalador. Ahora el desinstalador es siempre el limpio, sin ofertas de terceros.",
                            "Corretto: ScanKet installato con il programma -Yandex non si poteva rimuovere da «App e funzionalità» («Il file è in uso») perché l'antivirus eliminava il programma di disinstallazione. Ora è sempre quello pulito, senza offerte di terzi.",
                            "Corrigé : ScanKet installé avec le programme -Yandex ne pouvait pas être désinstallé dans « Applications et fonctionnalités » (« Le fichier est utilisé ») car l'antivirus supprimait son programme de désinstallation. Celui-ci est désormais toujours la version propre, sans offres tierces.",
                            "Behoben: Mit dem -Yandex-Installer installiertes ScanKet ließ sich unter „Apps & Features“ nicht entfernen („Datei wird verwendet“), weil Antivirenprogramme das Deinstallationsprogramm entfernten. Es ist jetzt immer die saubere Version ohne Drittanbieter-Angebote.",
                            "수정됨: -Yandex 설치 프로그램으로 설치한 ScanKet을 \"앱 및 기능\"에서 제거할 수 없던 문제(\"파일이 사용 중\")를 해결했습니다. 백신이 제거 프로그램을 삭제했기 때문이며, 이제 제거 프로그램은 항상 타사 제안이 없는 깨끗한 버전입니다." }
                }
            },            new Entry
            {
                Version = "1.2.2", Date = "2026-11-29",
                Items = new[]
                {
                    new[] { "Neon scroll bars and themed table headers in every window – no more white strip at the top of tables.",
                            "Неоновые полосы прокрутки и заголовки таблиц в общем стиле во всех окнах – белой полоски вверху таблиц больше нет.",
                            "所有窗口都采用霓虹滚动条和统一风格的表头，表格顶部不再出现白条。",
                            "Barras de desplazamiento neón y encabezados de tabla con el estilo del programa en todas las ventanas: ya no hay franja blanca arriba.",
                            "Barre di scorrimento al neon e intestazioni delle tabelle nello stile del programma in tutte le finestre: niente più striscia bianca in alto.",
                            "Barres de défilement néon et en-têtes de tableaux au style du programme dans toutes les fenêtres : plus de bande blanche en haut.",
                            "Neon-Bildlaufleisten und Tabellenköpfe im Programmstil in allen Fenstern – kein weißer Streifen mehr oben in Tabellen.",
                            "모든 창에 네온 스크롤 막대와 통일된 표 머리글을 적용하여 표 위쪽의 흰 줄이 사라졌습니다." },
                    new[] { "After a report is saved: \"Open folder\" and \"Open file\" buttons (the registry backup offers only the folder, so a .reg file is never imported by accident).",
                            "После сохранения отчёта – кнопки «Открыть папку» и «Открыть файл» (для резервной копии реестра – только папка, чтобы .reg-файл случайно не импортировался).",
                            "保存报告后提供“打开文件夹”和“打开文件”按钮（注册表备份只提供文件夹，以免误导入 .reg 文件）。",
                            "Tras guardar un informe: botones «Abrir carpeta» y «Abrir archivo» (la copia del registro solo ofrece la carpeta para no importar un .reg por error).",
                            "Dopo il salvataggio di un report: pulsanti «Apri cartella» e «Apri file» (per il backup del registro solo la cartella, così un .reg non viene importato per errore).",
                            "Après l'enregistrement d'un rapport : boutons « Ouvrir le dossier » et « Ouvrir le fichier » (pour la sauvegarde du registre, seulement le dossier, afin qu'un .reg ne soit pas importé par erreur).",
                            "Nach dem Speichern eines Berichts: Schaltflächen „Ordner öffnen“ und „Datei öffnen“ (bei der Registry-Sicherung nur der Ordner, damit keine .reg-Datei versehentlich importiert wird).",
                            "보고서 저장 후 \"폴더 열기\"와 \"파일 열기\" 버튼을 제공합니다(레지스트리 백업은 .reg 파일이 실수로 가져와지지 않도록 폴더만 제공)." },
                    new[] { "\"Largest files\" and \"File types\" lists: copy rows (Ctrl+C, right-click menu) and save to CSV.",
                            "Списки «Крупнейшие файлы» и «Типы файлов»: копирование строк (Ctrl+C, меню правой кнопки) и сохранение в CSV.",
                            "“最大文件”和“文件类型”列表：复制行（Ctrl+C、右键菜单）并保存为 CSV。",
                            "Listas «Archivos más grandes» y «Tipos de archivo»: copiar filas (Ctrl+C, menú contextual) y guardar en CSV.",
                            "Elenchi «File più grandi» e «Tipi di file»: copia delle righe (Ctrl+C, menu contestuale) e salvataggio in CSV.",
                            "Listes « Plus gros fichiers » et « Types de fichiers » : copie des lignes (Ctrl+C, menu contextuel) et enregistrement en CSV.",
                            "Listen „Größte Dateien“ und „Dateitypen“: Zeilen kopieren (Strg+C, Kontextmenü) und als CSV speichern.",
                            "\"가장 큰 파일\"과 \"파일 형식\" 목록: 행 복사(Ctrl+C, 오른쪽 클릭 메뉴) 및 CSV 저장." }
                }
            },            new Entry
            {
                Version = "1.2.1", Date = "2026-11-29",
                Items = new[]
                {
                    new[] { "History windows and the duplicates journal: copy selected rows (button, Ctrl+C, right-click menu; Ctrl+A selects all) and save the table to CSV for Excel.",
                            "Окна истории и журнал дубликатов: копирование выделенных строк (кнопка, Ctrl+C, меню правой кнопки; Ctrl+A – выделить всё) и сохранение таблицы в CSV для Excel.",
                            "历史窗口和重复项日志：复制所选行（按钮、Ctrl+C、右键菜单；Ctrl+A 全选），并可将表格保存为 CSV 供 Excel 使用。",
                            "Ventanas de historial y registro de duplicados: copiar las filas seleccionadas (botón, Ctrl+C, menú contextual; Ctrl+A selecciona todo) y guardar la tabla en CSV para Excel.",
                            "Finestre della cronologia e registro dei duplicati: copia delle righe selezionate (pulsante, Ctrl+C, menu contestuale; Ctrl+A seleziona tutto) e salvataggio della tabella in CSV per Excel.",
                            "Fenêtres d'historique et journal des doublons : copie des lignes sélectionnées (bouton, Ctrl+C, menu contextuel ; Ctrl+A tout sélectionner) et enregistrement du tableau en CSV pour Excel.",
                            "Verlaufsfenster und Duplikat-Protokoll: ausgewählte Zeilen kopieren (Schaltfläche, Strg+C, Kontextmenü; Strg+A wählt alles aus) und die Tabelle als CSV für Excel speichern.",
                            "기록 창과 중복 기록: 선택한 행 복사(버튼, Ctrl+C, 오른쪽 클릭 메뉴; Ctrl+A 전체 선택) 및 Excel용 CSV로 표 저장." }
                }
            },
            new Entry
            {
                Version = "1.2.0", Date = "2026-11-29",
                Items = new[]
                {
                    new[] { "Duplicate finder (button next to Drive optimization): exact comparison by size, content hash and – before anything is removed – byte by byte.",
                            "Поиск дубликатов (кнопка рядом с «Оптимизацией дисков»): точное сравнение по размеру, хэшу содержимого и – перед удалением – побайтно.",
                            "重复文件查找（“磁盘优化”旁的按钮）：按大小、内容哈希精确比较，删除前再逐字节核对。",
                            "Buscador de duplicados (botón junto a Optimizar unidades): comparación exacta por tamaño, hash del contenido y, antes de eliminar, byte a byte.",
                            "Ricerca duplicati (pulsante accanto a Ottimizza unità): confronto esatto per dimensione, hash del contenuto e, prima di rimuovere, byte per byte.",
                            "Recherche de doublons (bouton à côté d'Optimiser les lecteurs) : comparaison exacte par taille, hash du contenu et, avant suppression, octet par octet.",
                            "Duplikatsuche (Schaltfläche neben „Laufwerke optimieren“): exakter Vergleich nach Größe, Inhalts-Hash und – vor dem Entfernen – Byte für Byte.",
                            "중복 파일 찾기(드라이브 최적화 옆 버튼): 크기, 내용 해시로 정확히 비교하고 삭제 전에는 바이트 단위로 확인합니다." },
                    new[] { "Duplicates: reference folders that are never touched, rules for which copy stays (newest, oldest, shortest path, folder order), filters by file type and size, sorting, choice of groups for mass actions; at least one copy of every group always stays.",
                            "Дубликаты: эталонные папки, которые никогда не трогаются, правила выбора остающейся копии (новая, старая, короткий путь, порядок папок), фильтры по типу и размеру, сортировка, выбор групп для массовых действий; в каждой группе всегда остаётся хотя бы одна копия.",
                            "重复项：永不改动的参考文件夹、保留副本规则（最新、最旧、最短路径、文件夹顺序）、按类型和大小筛选、排序、选择批量操作的组；每组始终至少保留一个副本。",
                            "Duplicados: carpetas de referencia intocables, reglas para la copia que se queda (más reciente, más antigua, ruta más corta, orden de carpetas), filtros por tipo y tamaño, orden, elección de grupos; siempre queda al menos una copia por grupo.",
                            "Duplicati: cartelle di riferimento mai toccate, regole per la copia che resta (più recente, più vecchia, percorso più breve, ordine cartelle), filtri per tipo e dimensione, ordinamento, scelta dei gruppi; in ogni gruppo resta sempre almeno una copia.",
                            "Doublons : dossiers de référence jamais touchés, règles pour la copie conservée (plus récente, plus ancienne, chemin le plus court, ordre des dossiers), filtres par type et taille, tri, choix des groupes ; au moins une copie reste toujours par groupe.",
                            "Duplikate: Referenzordner, die nie angetastet werden, Regeln für die bleibende Kopie (neueste, älteste, kürzester Pfad, Ordnerreihenfolge), Filter nach Typ und Größe, Sortierung, Auswahl der Gruppen; in jeder Gruppe bleibt immer mindestens eine Kopie.",
                            "중복: 절대 건드리지 않는 기준 폴더, 남길 사본 규칙(최신, 가장 오래된 것, 짧은 경로, 폴더 순서), 형식·크기 필터, 정렬, 일괄 작업 그룹 선택; 각 그룹에는 항상 사본 하나 이상이 남습니다." },
                    new[] { "Removing duplicates: to the Recycle Bin (default), to a quarantine folder on the same drive, or permanently with an extra confirmation; a journal of every operation and undo.",
                            "Удаление дубликатов: в корзину (по умолчанию), в карантин на том же диске или навсегда с дополнительным подтверждением; журнал каждой операции и отмена.",
                            "删除重复项：移到回收站（默认）、移到同一驱动器的隔离区，或经额外确认后永久删除；每次操作都有日志并可撤消。",
                            "Eliminar duplicados: a la papelera (por defecto), a una cuarentena en la misma unidad o para siempre con confirmación adicional; registro de cada operación y deshacer.",
                            "Rimozione duplicati: nel Cestino (predefinito), in quarantena sulla stessa unità o per sempre con conferma aggiuntiva; registro di ogni operazione e annullamento.",
                            "Suppression des doublons : vers la corbeille (par défaut), en quarantaine sur le même lecteur ou définitivement avec confirmation supplémentaire ; journal de chaque opération et annulation.",
                            "Entfernen von Duplikaten: in den Papierkorb (Standard), in eine Quarantäne auf demselben Laufwerk oder endgültig mit zusätzlicher Bestätigung; Protokoll jedes Vorgangs und Rückgängig.",
                            "중복 삭제: 휴지통(기본), 같은 드라이브의 격리 폴더, 또는 추가 확인 후 영구 삭제; 모든 작업 기록과 실행 취소." },
                    new[] { "History in Drive health, Drive performance, Cleanup and Drive optimization.",
                            "История в разделах «Состояние дисков», «Производительность дисков», «Очистка» и «Оптимизация дисков».",
                            "“磁盘状态”“磁盘性能”“清理”和“磁盘优化”新增历史记录。",
                            "Historial en Salud de unidades, Rendimiento, Limpieza y Optimización.",
                            "Cronologia in Stato unità, Prestazioni, Pulizia e Ottimizzazione.",
                            "Historique dans Santé des lecteurs, Performances, Nettoyage et Optimisation.",
                            "Verlauf in Laufwerkszustand, Laufwerksleistung, Bereinigung und Optimierung.",
                            "드라이브 상태, 드라이브 성능, 정리, 드라이브 최적화에 기록이 추가되었습니다." },
                    new[] { "Drive health shows what changed since the last check: media errors, bad sectors (SATA), wear and data written; growing errors are highlighted in red.",
                            "«Состояние дисков» показывает, что изменилось с прошлой проверки: ошибки носителя, плохие секторы (SATA), износ и объём записи; рост ошибок выделяется красным.",
                            "“磁盘状态”显示自上次检查以来的变化：介质错误、坏扇区（SATA）、磨损和写入量；错误增加会以红色突出显示。",
                            "Salud de unidades muestra qué cambió desde la última comprobación: errores de medio, sectores dañados (SATA), desgaste y datos escritos; el aumento de errores se resalta en rojo.",
                            "Stato unità mostra cosa è cambiato dall'ultimo controllo: errori del supporto, settori danneggiati (SATA), usura e dati scritti; l'aumento degli errori è evidenziato in rosso.",
                            "Santé des lecteurs montre ce qui a changé depuis la dernière vérification : erreurs du support, secteurs défectueux (SATA), usure et données écrites ; la hausse des erreurs est surlignée en rouge.",
                            "Der Laufwerkszustand zeigt, was sich seit der letzten Prüfung geändert hat: Medienfehler, defekte Sektoren (SATA), Verschleiß und geschriebene Daten; steigende Fehler werden rot hervorgehoben.",
                            "드라이브 상태에서 지난 검사 이후 변화(매체 오류, 불량 섹터(SATA), 마모, 쓰기량)를 보여 주며, 오류 증가는 빨간색으로 강조합니다." },
                    new[] { "In the -Yandex installer the Yandex Browser offer is now off by default: the browser is installed only if you tick it yourself.",
                            "В инсталляторе -Yandex предложение Яндекс Браузера теперь выключено по умолчанию: браузер установится, только если вы сами поставите галочку.",
                            "在 -Yandex 安装程序中，Yandex 浏览器推荐现在默认关闭：只有您自己勾选才会安装。",
                            "En el instalador -Yandex la oferta de Yandex Browser ahora está desactivada por defecto: solo se instala si marca la casilla.",
                            "Nel programma di installazione -Yandex l'offerta di Yandex Browser ora è disattivata per impostazione predefinita: viene installato solo se metti tu la spunta.",
                            "Dans le programme d'installation -Yandex, l'offre Yandex Browser est désormais décochée par défaut : le navigateur n'est installé que si vous cochez la case.",
                            "Im -Yandex-Installer ist das Yandex-Browser-Angebot jetzt standardmäßig aus: Der Browser wird nur installiert, wenn Sie selbst den Haken setzen.",
                            "-Yandex 설치 프로그램에서 Yandex 브라우저 제안이 이제 기본적으로 꺼져 있습니다. 직접 선택해야만 설치됩니다." }
                }
            },
            new Entry
            {
                Version = "1.1.0", Date = "2026-11-29",
                Items = new[]
                {
                    new[] { "Safer deletion: the delete button now stands apart from the other buttons, with an (i) next to it explaining how deletion works.",
                            "Безопасное удаление: кнопка удаления стоит отдельно от остальных, рядом – (i) с объяснением, как работает удаление.",
                            "更安全的删除：删除按钮与其他按钮分开，旁边的 (i) 说明删除的工作方式。",
                            "Eliminación más segura: el botón de eliminar está separado de los demás, con una (i) que explica cómo funciona.",
                            "Eliminazione più sicura: il pulsante Elimina è separato dagli altri, con una (i) che spiega come funziona.",
                            "Suppression plus sûre : le bouton Supprimer est séparé des autres, avec un (i) qui explique son fonctionnement.",
                            "Sichereres Löschen: Die Löschen-Schaltfläche steht getrennt von den anderen, daneben erklärt ein (i), wie das Löschen funktioniert.",
                            "더 안전한 삭제: 삭제 버튼을 다른 버튼과 분리하고, 옆의 (i)에서 삭제 방식을 설명합니다." },
                    new[] { "Before deleting, a window shows exactly what goes away: path, size, number of files and folders, the largest contents. \"Cancel\" is the default button; large deletions need an extra tick.",
                            "Перед удалением окно показывает, что именно будет удалено: путь, размер, число файлов и папок, крупнейшее содержимое. По умолчанию выбрана «Отмена», для больших объёмов нужна дополнительная галочка.",
                            "删除前会显示具体内容：路径、大小、文件和文件夹数量以及最大的内容。默认按钮为“取消”，大量删除需要额外勾选确认。",
                            "Antes de eliminar, una ventana muestra exactamente qué se borra: ruta, tamaño, número de archivos y carpetas y el contenido más grande. «Cancelar» es el botón predeterminado; los borrados grandes requieren una casilla adicional.",
                            "Prima di eliminare, una finestra mostra esattamente cosa verrà rimosso: percorso, dimensione, numero di file e cartelle, contenuto più grande. «Annulla» è il pulsante predefinito; le eliminazioni grandi richiedono una spunta in più.",
                            "Avant la suppression, une fenêtre montre précisément ce qui disparaît : chemin, taille, nombre de fichiers et de dossiers, plus gros contenus. « Annuler » est le bouton par défaut ; les grosses suppressions demandent une case à cocher en plus.",
                            "Vor dem Löschen zeigt ein Fenster genau, was entfernt wird: Pfad, Größe, Anzahl der Dateien und Ordner, die größten Inhalte. „Abbrechen“ ist die Standardschaltfläche; große Löschvorgänge brauchen ein zusätzliches Häkchen.",
                            "삭제 전에 경로, 크기, 파일·폴더 수, 가장 큰 항목 등 삭제될 내용을 정확히 보여 줍니다. 기본 버튼은 \"취소\"이며, 대용량 삭제는 추가 확인이 필요합니다." },
                    new[] { "Del and Shift+Del work only on the item you selected – never on whatever is under the mouse pointer.",
                            "Del и Shift+Del удаляют только выбранный вами объект, а не то, что оказалось под курсором мыши.",
                            "Del 和 Shift+Del 只作用于您选中的项目，而不是鼠标指针下的项目。",
                            "Supr y Mayús+Supr solo actúan sobre el elemento seleccionado, nunca sobre lo que está bajo el puntero.",
                            "Canc e Maiusc+Canc agiscono solo sull'elemento selezionato, mai su ciò che si trova sotto il puntatore.",
                            "Suppr et Maj+Suppr n'agissent que sur l'élément sélectionné, jamais sur ce qui se trouve sous le pointeur.",
                            "Entf und Umschalt+Entf wirken nur auf das ausgewählte Element – nie auf das, was unter dem Mauszeiger liegt.",
                            "Del과 Shift+Del은 마우스 포인터 아래 항목이 아니라 선택한 항목에만 적용됩니다." },
                    new[] { "A warning when the drive has no Recycle Bin (USB sticks, network drives): deletion there is permanent.",
                            "Предупреждение, если на диске нет корзины (флешки, сетевые диски): там удаление безвозвратное.",
                            "当驱动器没有回收站（U 盘、网络驱动器）时会发出警告：在那里删除是永久的。",
                            "Aviso cuando la unidad no tiene papelera (memorias USB, unidades de red): allí la eliminación es permanente.",
                            "Avviso quando l'unità non ha il Cestino (chiavette USB, unità di rete): lì l'eliminazione è definitiva.",
                            "Avertissement quand le lecteur n'a pas de corbeille (clés USB, lecteurs réseau) : la suppression y est définitive.",
                            "Warnung, wenn das Laufwerk keinen Papierkorb hat (USB-Sticks, Netzlaufwerke): Löschen ist dort endgültig.",
                            "휴지통이 없는 드라이브(USB, 네트워크 드라이브)에서는 영구 삭제된다는 경고를 표시합니다." },
                    new[] { "Deletion journal: what was deleted, when and how, with the list of removed files.",
                            "Журнал удалений: что, когда и как удалено, со списком удалённых файлов.",
                            "删除日志：记录删除了什么、何时以及如何删除，并列出已删除的文件。",
                            "Registro de eliminaciones: qué, cuándo y cómo se eliminó, con la lista de archivos.",
                            "Registro delle eliminazioni: cosa, quando e come è stato eliminato, con l'elenco dei file.",
                            "Journal des suppressions : quoi, quand et comment, avec la liste des fichiers supprimés.",
                            "Löschprotokoll: was, wann und wie gelöscht wurde, mit der Liste der entfernten Dateien.",
                            "삭제 기록: 무엇을 언제 어떻게 삭제했는지와 삭제된 파일 목록을 남깁니다." },
                    new[] { "\"Version history\" in the About window.",
                            "«История версий» в окне «О программе».",
                            "“关于”窗口中新增“版本历史”。",
                            "«Historial de versiones» en la ventana Acerca de.",
                            "«Cronologia versioni» nella finestra Informazioni.",
                            "« Historique des versions » dans la fenêtre À propos.",
                            "„Versionsverlauf“ im Fenster „Über“.",
                            "정보 창에 \"버전 기록\"이 추가되었습니다." },
                    new[] { "The main installer (ScanKet_Setup_1.1.0.exe) has no third-party offers; the variant with the Yandex Browser offer is ScanKet_Setup_1.1.0-Yandex.exe.",
                            "Основной инсталлятор (ScanKet_Setup_1.1.0.exe) – без сторонних предложений; вариант с предложением Яндекс Браузера – ScanKet_Setup_1.1.0-Yandex.exe.",
                            "主安装程序 (ScanKet_Setup_1.1.0.exe) 不含第三方推荐；带 Yandex 浏览器推荐的版本为 ScanKet_Setup_1.1.0-Yandex.exe。",
                            "El instalador principal (ScanKet_Setup_1.1.0.exe) no incluye ofertas de terceros; la variante con Yandex Browser es ScanKet_Setup_1.1.0-Yandex.exe.",
                            "Il programma di installazione principale (ScanKet_Setup_1.1.0.exe) non contiene offerte di terzi; la variante con Yandex Browser è ScanKet_Setup_1.1.0-Yandex.exe.",
                            "Le programme d'installation principal (ScanKet_Setup_1.1.0.exe) ne contient aucune offre tierce ; la variante avec Yandex Browser est ScanKet_Setup_1.1.0-Yandex.exe.",
                            "Der Hauptinstaller (ScanKet_Setup_1.1.0.exe) enthält keine Drittanbieter-Angebote; die Variante mit Yandex Browser heißt ScanKet_Setup_1.1.0-Yandex.exe.",
                            "기본 설치 프로그램(ScanKet_Setup_1.1.0.exe)에는 타사 제안이 없으며, Yandex 브라우저 제안이 있는 버전은 ScanKet_Setup_1.1.0-Yandex.exe입니다." }
                }
            },
            new Entry
            {
                Version = "1.0.0", Date = "2026-11-28",
                Items = new[]
                {
                    new[] { "First public release: neon sunburst map of disk space, drive health (S.M.A.R.T.), drive speed test, safe cleanup, HDD defragmentation and SSD TRIM, 8 languages, dark and light themes.",
                            "Первый публичный выпуск: неоновая карта занятого места, здоровье дисков (S.M.A.R.T.), тест скорости, безопасная очистка, дефрагментация HDD и TRIM для SSD, 8 языков, тёмная и светлая темы.",
                            "首个公开版本：霓虹旭日图磁盘空间地图、磁盘健康 (S.M.A.R.T.)、速度测试、安全清理、HDD 碎片整理与 SSD TRIM、8 种语言、深色和浅色主题。",
                            "Primera versión pública: mapa solar neón del espacio, salud de unidades (S.M.A.R.T.), prueba de velocidad, limpieza segura, desfragmentación de HDD y TRIM para SSD, 8 idiomas, temas oscuro y claro.",
                            "Prima versione pubblica: mappa sunburst al neon dello spazio, salute delle unità (S.M.A.R.T.), test di velocità, pulizia sicura, deframmentazione HDD e TRIM per SSD, 8 lingue, tema scuro e chiaro.",
                            "Première version publique : carte solaire néon de l'espace disque, santé des lecteurs (S.M.A.R.T.), test de vitesse, nettoyage sûr, défragmentation HDD et TRIM SSD, 8 langues, thèmes sombre et clair.",
                            "Erste öffentliche Version: Neon-Sunburst-Karte der Speichernutzung, Laufwerkszustand (S.M.A.R.T.), Geschwindigkeitstest, sichere Bereinigung, HDD-Defragmentierung und SSD-TRIM, 8 Sprachen, dunkles und helles Design.",
                            "첫 공개 버전: 네온 선버스트 디스크 사용량 지도, 드라이브 상태(S.M.A.R.T.), 속도 테스트, 안전한 정리, HDD 조각 모음과 SSD TRIM, 8개 언어, 어두운/밝은 테마." },
                    new[] { "Cleanup cannot be redirected by a folder swapped for a link (junction): every file is checked and deleted through its own handle.",
                            "Очистку нельзя перенаправить подменой папки на ссылку (junction): каждый файл проверяется и удаляется через собственный дескриптор.",
                            "清理无法通过将文件夹替换为链接（junction）来重定向：每个文件都通过自身句柄检查并删除。",
                            "La limpieza no puede redirigirse sustituyendo una carpeta por un enlace (junction): cada archivo se comprueba y elimina mediante su propio identificador.",
                            "La pulizia non può essere deviata sostituendo una cartella con un collegamento (junction): ogni file viene verificato ed eliminato tramite il proprio handle.",
                            "Le nettoyage ne peut pas être détourné en remplaçant un dossier par un lien (junction) : chaque fichier est vérifié et supprimé via son propre handle.",
                            "Die Bereinigung lässt sich nicht durch einen gegen eine Verknüpfung (Junction) getauschten Ordner umleiten: Jede Datei wird über ihr eigenes Handle geprüft und gelöscht.",
                            "폴더를 링크(junction)로 바꿔치기해도 정리 작업이 다른 곳으로 향하지 않습니다. 각 파일을 자체 핸들로 확인하고 삭제합니다." }
                }
            }
        };
    }
}
