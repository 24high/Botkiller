using Botkiller.App.Helpers;
using Botkiller.App.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace Botkiller.App.Services
{
    public sealed class LocalizationService : ObservableObject
    {
        private const string DefaultLanguageCode = "de";

        private static readonly IReadOnlyDictionary<string, Dictionary<string, string>> Translations = BuildTranslations();
        private readonly ReadOnlyObservableCollection<LanguageOption> availableLanguages;
        private LanguageOption selectedLanguage;

        private LocalizationService()
        {
            var languages = new ObservableCollection<LanguageOption>
            {
                new LanguageOption("de", "Deutsch", "de-DE"),
                new LanguageOption("en", "English", "en-US"),
                new LanguageOption("es", "Español", "es-ES"),
                new LanguageOption("fr", "Français", "fr-FR"),
                new LanguageOption("it", "Italiano", "it-IT"),
                new LanguageOption("hi", "हिंदी", "hi-IN"),
                new LanguageOption("zh", "中文", "zh-CN"),
                new LanguageOption("ru", "Русский", "ru-RU")
            };

            availableLanguages = new ReadOnlyObservableCollection<LanguageOption>(languages);
            selectedLanguage = availableLanguages.First(language => language.Code == DefaultLanguageCode);
            ApplyCulture(selectedLanguage.Culture);
        }

        public static LocalizationService Instance { get; } = new LocalizationService();

        public event EventHandler LanguageChanged;

        public ReadOnlyObservableCollection<LanguageOption> AvailableLanguages
        {
            get { return availableLanguages; }
        }

        public LanguageOption SelectedLanguage
        {
            get { return selectedLanguage; }
            set
            {
                if (value == null)
                {
                    return;
                }

                if (SetProperty(ref selectedLanguage, value))
                {
                    ApplyCulture(value.Culture);
                    OnPropertyChanged("Item[]");
                    OnPropertyChanged(nameof(CurrentLanguageCode));

                    var handler = LanguageChanged;
                    if (handler != null)
                    {
                        handler(this, EventArgs.Empty);
                    }
                }
            }
        }

        public string CurrentLanguageCode
        {
            get { return selectedLanguage == null ? DefaultLanguageCode : selectedLanguage.Code; }
        }

        public string this[string key]
        {
            get { return Get(key); }
        }

        public string Get(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return string.Empty;
            }

            var languageCode = CurrentLanguageCode;
            if (TryGet(languageCode, key, out var translated))
            {
                return translated;
            }

            if (!string.Equals(languageCode, DefaultLanguageCode, StringComparison.OrdinalIgnoreCase) && TryGet(DefaultLanguageCode, key, out translated))
            {
                return translated;
            }

            if (!string.Equals(languageCode, "en", StringComparison.OrdinalIgnoreCase) && TryGet("en", key, out translated))
            {
                return translated;
            }

            return key;
        }

        public string TranslateValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            if (TryGet(CurrentLanguageCode, value, out var translated) || TryGet(DefaultLanguageCode, value, out translated) || TryGet("en", value, out translated))
            {
                return translated;
            }

            if (TryTranslateDynamicValue(value, out translated))
            {
                return translated;
            }

            return value;
        }

        public string Format(string key, params object[] arguments)
        {
            return string.Format(CultureInfo.CurrentCulture, Get(key), arguments ?? new object[0]);
        }

        private static bool TryGet(string languageCode, string key, out string value)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(languageCode) || string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            if (!Translations.TryGetValue(languageCode, out var translations))
            {
                return false;
            }

            return translations.TryGetValue(key, out value);
        }

        private static void ApplyCulture(CultureInfo culture)
        {
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;
        }

        private bool TryTranslateDynamicValue(string value, out string translated)
        {
            translated = null;

            if (TryTranslatePrefix(value, "Fehler: ", "value.errorPrefix", out translated))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Wende Änderung an: ", "progress.applyItem", out translated))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Sichere Dienst ", "progress.backupService", out translated))
            {
                return true;
            }

            if (TryGet(CurrentLanguageCode, value, out translated) || TryGet(DefaultLanguageCode, value, out translated) || TryGet("en", value, out translated))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Sichere ", "progress.backupItem", out translated))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Wiederherstellung: ", "progress.restoreItem", out translated))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Deaktiviere Dienst ", "progress.disableService", out translated))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Systemwiederherstellungspunkt erstellt. Sequenz: ", "value.restorePointCreatedSequence", out translated, true))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Systemwiederherstellungspunkt verfügbar. Sequenz: ", "value.restorePointAvailableSequence", out translated, false, ". Windows hat wegen Frequenzlimit keinen neuen Punkt angelegt."))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Systemwiederherstellungspunkt nicht erstellt. Rückgabecode: ", "value.restorePointNotCreatedCode", out translated))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Systemwiederherstellungspunkt nicht verfügbar: ", "value.restorePointUnavailable", out translated))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Systemwiederherstellungspunkt von Windows angenommen, aber nicht nachweisbar. ", "value.restorePointNotVerified", out translated))
            {
                return true;
            }

            if (TryTranslatePrefix(value, "Windows-Frequenzlimit für Wiederherstellungspunkte: ", "value.restorePointFrequency", out translated, false, " Minute(n)."))
            {
                return true;
            }

            return false;
        }

        private bool TryTranslatePrefix(string value, string prefix, string formatKey, out string translated, bool trimTrailingPeriod)
        {
            return TryTranslatePrefix(value, prefix, formatKey, out translated, trimTrailingPeriod, string.Empty);
        }

        private bool TryTranslatePrefix(string value, string prefix, string formatKey, out string translated)
        {
            return TryTranslatePrefix(value, prefix, formatKey, out translated, false, string.Empty);
        }

        private bool TryTranslatePrefix(string value, string prefix, string formatKey, out string translated, bool trimTrailingPeriod, string suffixToTrim)
        {
            translated = null;
            if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(prefix) || !value.StartsWith(prefix, StringComparison.Ordinal))
            {
                return false;
            }

            var remainder = value.Substring(prefix.Length);
            if (!string.IsNullOrWhiteSpace(suffixToTrim) && remainder.EndsWith(suffixToTrim, StringComparison.Ordinal))
            {
                remainder = remainder.Substring(0, remainder.Length - suffixToTrim.Length);
            }

            if (trimTrailingPeriod && remainder.EndsWith(".", StringComparison.Ordinal))
            {
                remainder = remainder.Substring(0, remainder.Length - 1);
            }

            translated = Format(formatKey, TranslateValue(remainder));
            return true;
        }

        private static IReadOnlyDictionary<string, Dictionary<string, string>> BuildTranslations()
        {
            var de = new Dictionary<string, string>(StringComparer.Ordinal);
            var en = new Dictionary<string, string>(StringComparer.Ordinal);
            var es = new Dictionary<string, string>(StringComparer.Ordinal);
            var fr = new Dictionary<string, string>(StringComparer.Ordinal);
            var it = new Dictionary<string, string>(StringComparer.Ordinal);
            var hi = new Dictionary<string, string>(StringComparer.Ordinal);
            var zh = new Dictionary<string, string>(StringComparer.Ordinal);
            var ru = new Dictionary<string, string>(StringComparer.Ordinal);

            Add(de, en, es, fr, it, hi, zh, ru,
                "app.title",
                "Botkiller",
                "Botkiller",
                "Botkiller",
                "Botkiller",
                "Botkiller",
                "Botkiller",
                "Botkiller",
                "Botkiller");

            Add(de, en, es, fr, it, hi, zh, ru, "common.cancel", "Abbrechen", "Cancel", "Cancelar", "Annuler", "Annulla", "रद्द करें", "取消", "Отмена");
            Add(de, en, es, fr, it, hi, zh, ru, "common.close", "Schließen", "Close", "Cerrar", "Fermer", "Chiudi", "बंद करें", "关闭", "Закрыть");
            Add(de, en, es, fr, it, hi, zh, ru, "common.ok", "OK", "OK", "OK", "OK", "OK", "ठीक", "确定", "ОК");
            Add(de, en, es, fr, it, hi, zh, ru, "common.yes", "Ja", "Yes", "Sí", "Oui", "Sì", "हाँ", "是", "Да");
            Add(de, en, es, fr, it, hi, zh, ru, "common.no", "Nein", "No", "No", "Non", "No", "नहीं", "否", "Нет");
            Add(de, en, es, fr, it, hi, zh, ru, "main.language", "Sprache", "Language", "Idioma", "Langue", "Lingua", "भाषा", "语言", "Язык");
            Add(de, en, es, fr, it, hi, zh, ru, "main.subtitle", "Defensive Admin- und Forensik-Anwendung für autorisierte Windows-11-Systeme. Standardfluss: Scan, Vorschau, Backup, explizite Bestätigung, dann reversible Änderung.", "Defensive admin and forensics application for authorized Windows 11 systems. Default flow: scan, preview, backup, explicit confirmation, then reversible change.", "Aplicación defensiva de administración y forense para sistemas Windows 11 autorizados. Flujo predeterminado: escaneo, vista previa, copia de seguridad, confirmación explícita y luego cambio reversible.", "Application défensive d'administration et d'analyse forensique pour systèmes Windows 11 autorisés. Flux par défaut : analyse, aperçu, sauvegarde, confirmation explicite, puis modification réversible.", "Applicazione difensiva di amministrazione e analisi forense per sistemi Windows 11 autorizzati. Flusso predefinito: scansione, anteprima, backup, conferma esplicita, quindi modifica reversibile.", "अधिकृत Windows 11 सिस्टमों के लिए रक्षात्मक एडमिन और फॉरेंसिक अनुप्रयोग। डिफ़ॉल्ट प्रवाह: स्कैन, प्रीव्यू, बैकअप, स्पष्ट पुष्टि, फिर रिवर्सिबल बदलाव।", "面向授权 Windows 11 系统的防御型管理与取证应用。默认流程：扫描、预览、备份、明确确认，然后执行可逆更改。", "Защитное административное и криминалистическое приложение для авторизованных систем Windows 11. Стандартный порядок: сканирование, предварительный просмотр, резервное копирование, явное подтверждение, затем обратимое изменение.");
            Add(de, en, es, fr, it, hi, zh, ru, "main.dryRun", "Nur Vorschau / Dry-Run", "Preview only / dry run", "Solo vista previa / simulación", "Aperçu uniquement / simulation", "Solo anteprima / simulazione", "केवल प्रीव्यू / ड्राइ रन", "仅预览 / 演练", "Только предварительный просмотр / пробный запуск");
            Add(de, en, es, fr, it, hi, zh, ru, "main.highRiskHint", "High deaktiviert nur nach zweiter Bestätigung. Kritische Windows-Kerndienste und heikle Persistenzpunkte bleiben scan-only oder sind hart geschützt.", "High only disables after a second confirmation. Critical Windows core services and sensitive persistence points remain scan-only or are hard-protected.", "High solo desactiva tras una segunda confirmación. Los servicios críticos del núcleo de Windows y los puntos de persistencia sensibles siguen siendo solo de escaneo o están protegidos estrictamente.", "Le niveau High ne désactive qu'après une seconde confirmation. Les services Windows critiques et les points de persistance sensibles restent en mode analyse seule ou sont strictement protégés.", "High disattiva solo dopo una seconda conferma. I servizi principali critici di Windows e i punti di persistenza sensibili restano solo in scansione o rigidamente protetti.", "High केवल दूसरी पुष्टि के बाद ही अक्षम करता है। महत्वपूर्ण Windows कोर सेवाएँ और संवेदनशील स्थायित्व बिंदु केवल स्कैन-ओनली रहते हैं या कड़ाई से सुरक्षित होते हैं।", "High 仅在二次确认后才会禁用。关键 Windows 核心服务和敏感持久化点保持仅扫描状态或受到严格保护。", "Уровень High отключает только после второго подтверждения. Критические системные службы Windows и чувствительные точки закрепления остаются только для сканирования или жестко защищены.");
            Add(de, en, es, fr, it, hi, zh, ru, "main.group.autoruns", "Autostartmechanismen", "Autorun mechanisms", "Mecanismos de autoarranque", "Mécanismes d'exécution automatique", "Meccanismi di avvio automatico", "ऑटोरन मैकेनिज़्म", "自启动机制", "Механизмы автозапуска");
            Add(de, en, es, fr, it, hi, zh, ru, "main.group.autoruns.description", "Alle aktivierten Mechanismen werden im Scan berücksichtigt. Registry-32/64-Sichten und versteckte Aufgaben werden getrennt bzw. mitgeführt.", "All enabled mechanisms are included in the scan. Registry 32/64-bit views and hidden tasks are handled separately as needed.", "Todos los mecanismos habilitados se incluyen en el escaneo. Las vistas del registro de 32/64 bits y las tareas ocultas se manejan por separado según corresponda.", "Tous les mécanismes activés sont inclus dans l'analyse. Les vues du registre 32/64 bits et les tâches masquées sont gérées séparément selon les besoins.", "Tutti i meccanismi abilitati sono inclusi nella scansione. Le viste del registro a 32/64 bit e le attività nascoste sono gestite separatamente quando necessario.", "सभी सक्षम मैकेनिज़्म स्कैन में शामिल किए जाते हैं। 32/64-बिट रजिस्ट्री व्यू और छिपे हुए टास्क आवश्यकता अनुसार अलग-अलग संभाले जाते हैं।", "所有已启用的机制都会纳入扫描。32/64 位注册表视图和隐藏任务会按需分别处理。", "Все включенные механизмы учитываются при сканировании. 32/64-разрядные представления реестра и скрытые задачи обрабатываются отдельно по мере необходимости.");
            Add(de, en, es, fr, it, hi, zh, ru, "main.group.services", "Dienste", "Services", "Servicios", "Services", "Servizi", "सेवाएँ", "服务", "Службы");
            Add(de, en, es, fr, it, hi, zh, ru, "main.group.services.description", "Auto- und Delayed-Auto-Start-Dienste werden immer gescannt. Die Stufe steuert nur, wie aggressiv optionale Dienste zur Deaktivierung vorgeschlagen werden.", "Automatic and delayed-auto-start services are always scanned. The level only controls how aggressively optional services are suggested for disabling.", "Los servicios de inicio automático y automático diferido siempre se analizan. El nivel solo controla cuán agresivamente se sugieren los servicios opcionales para desactivación.", "Les services démarrés automatiquement et en démarrage différé sont toujours analysés. Le niveau contrôle seulement l'agressivité des suggestions de désactivation des services optionnels.", "I servizi con avvio automatico e automatico ritardato vengono sempre analizzati. Il livello controlla solo quanto aggressivamente i servizi opzionali vengono suggeriti per la disattivazione.", "ऑटोमैटिक और डिलेड-ऑटो-स्टार्ट सेवाएँ हमेशा स्कैन की जाती हैं। स्तर केवल यह नियंत्रित करता है कि वैकल्पिक सेवाओं को अक्षम करने का सुझाव कितनी आक्रामकता से दिया जाए।", "自动启动和延迟自动启动服务始终会被扫描。该级别仅控制对可选服务提出禁用建议的激进程度。", "Службы с автоматическим и отложенным автоматическим запуском всегда сканируются. Уровень только определяет, насколько агрессивно будут предлагаться к отключению необязательные службы.");
            Add(de, en, es, fr, it, hi, zh, ru, "main.group.services.warning", "High versucht viele nicht geschützte optionale Dienste zu deaktivieren, aber nur mit harter Schutzliste, Abhängigkeitsprüfung und zweiter Bestätigung.", "High tries to disable many unprotected optional services, but only with a hard protection list, dependency checks, and a second confirmation.", "High intenta desactivar muchos servicios opcionales no protegidos, pero solo con una lista de protección estricta, comprobaciones de dependencias y una segunda confirmación.", "Le niveau High tente de désactiver de nombreux services optionnels non protégés, mais uniquement avec une liste de protection stricte, des vérifications de dépendances et une seconde confirmation.", "High tenta di disattivare molti servizi opzionali non protetti, ma solo con una lista di protezione rigida, controlli delle dipendenze e una seconda conferma.", "High कई असुरक्षित वैकल्पिक सेवाओं को अक्षम करने का प्रयास करता है, लेकिन केवल सख्त सुरक्षा सूची, डिपेंडेंसी जांच और दूसरी पुष्टि के साथ।", "High 会尝试禁用许多未受保护的可选服务，但仅在严格保护列表、依赖关系检查和二次确认的前提下执行。", "Уровень High пытается отключать многие незащищенные необязательные службы, но только при наличии жесткого списка защиты, проверки зависимостей и второго подтверждения.");
            Add(de, en, es, fr, it, hi, zh, ru, "main.serviceLevel.off", "Aus", "Off", "Desactivado", "Désactivé", "Disattivato", "बंद", "关闭", "Выкл.");
            Add(de, en, es, fr, it, hi, zh, ru, "main.serviceLevel.low", "Low", "Low", "Bajo", "Faible", "Basso", "निम्न", "低", "Низкий");
            Add(de, en, es, fr, it, hi, zh, ru, "main.serviceLevel.medium", "Medium", "Medium", "Medio", "Moyen", "Medio", "मध्यम", "中", "Средний");
            Add(de, en, es, fr, it, hi, zh, ru, "main.serviceLevel.high", "High", "High", "Alto", "Élevé", "Alto", "उच्च", "高", "Высокий");
            Add(de, en, es, fr, it, hi, zh, ru, "main.group.rootkits", "Rootkit- und Treiberprüfung", "Rootkit and driver inspection", "Inspección de rootkits y controladores", "Inspection des rootkits et pilotes", "Controllo rootkit e driver", "रूटकिट और ड्राइवर जाँच", "Rootkit 与驱动检查", "Проверка руткитов и драйверов");
            Add(de, en, es, fr, it, hi, zh, ru, "main.group.backup", "Backup / Restore", "Backup / restore", "Copia de seguridad / restauración", "Sauvegarde / restauration", "Backup / ripristino", "बैकअप / पुनर्स्थापन", "备份 / 还原", "Резервное копирование / восстановление");
            Add(de, en, es, fr, it, hi, zh, ru, "main.group.backup.description", "Vor Änderungen wird ein frisches Backup erstellt. Backup-Manifest und Artefakte werden unter ProgramData gespeichert.", "A fresh backup is created before changes. The backup manifest and artifacts are stored under ProgramData.", "Se crea una copia de seguridad nueva antes de los cambios. El manifiesto y los artefactos se guardan en ProgramData.", "Une nouvelle sauvegarde est créée avant les modifications. Le manifeste et les artefacts sont stockés dans ProgramData.", "Prima delle modifiche viene creato un nuovo backup. Manifest e artefatti sono salvati in ProgramData.", "परिवर्तनों से पहले एक नया बैकअप बनाया जाता है। बैकअप मैनिफेस्ट और आर्टिफैक्ट ProgramData में सहेजे जाते हैं।", "更改前会创建新的备份。备份清单和工件存储在 ProgramData 下。", "Перед изменениями создается свежая резервная копия. Манифест и артефакты сохраняются в ProgramData.");
            Add(de, en, es, fr, it, hi, zh, ru, "main.button.scan", "Scan starten", "Start scan", "Iniciar escaneo", "Démarrer l'analyse", "Avvia scansione", "स्कैन शुरू करें", "开始扫描", "Запустить сканирование");
            Add(de, en, es, fr, it, hi, zh, ru, "main.button.apply", "Auswahl übernehmen", "Apply selection", "Aplicar selección", "Appliquer la sélection", "Applica selezione", "चयन लागू करें", "应用所选项", "Применить выбор");
            Add(de, en, es, fr, it, hi, zh, ru, "main.button.selectAll", "Alles auswählen", "Select all", "Seleccionar todo", "Tout sélectionner", "Seleziona tutto", "सभी चुनें", "全选", "Выбрать все");
            Add(de, en, es, fr, it, hi, zh, ru, "main.button.selectNone", "Alles abwählen", "Select none", "Deseleccionar todo", "Tout désélectionner", "Deseleziona tutto", "सब हटाएँ", "全部取消选择", "Снять все выделения");
            Add(de, en, es, fr, it, hi, zh, ru, "main.button.backup", "Backup erstellen", "Create backup", "Crear copia de seguridad", "Créer une sauvegarde", "Crea backup", "बैकअप बनाएं", "创建备份", "Создать резервную копию");
            Add(de, en, es, fr, it, hi, zh, ru, "main.button.restore", "Wiederherstellen", "Restore", "Restaurar", "Restaurer", "Ripristina", "पुनर्स्थापित करें", "还原", "Восстановить");
            Add(de, en, es, fr, it, hi, zh, ru, "main.button.export", "Bericht exportieren", "Export report", "Exportar informe", "Exporter le rapport", "Esporta rapporto", "रिपोर्ट निर्यात करें", "导出报告", "Экспортировать отчет");
            Add(de, en, es, fr, it, hi, zh, ru, "main.button.log", "Protokoll anzeigen", "Show log", "Mostrar registro", "Afficher le journal", "Mostra log", "लॉग दिखाएँ", "显示日志", "Показать журнал");
            Add(de, en, es, fr, it, hi, zh, ru, "main.button.cancel", "Abbrechen", "Cancel", "Cancelar", "Annuler", "Annulla", "रद्द करें", "取消", "Отмена");
            Add(de, en, es, fr, it, hi, zh, ru, "main.resultCount", "Gesamtbefunde: {0}", "Total findings: {0}", "Hallazgos totales: {0}", "Résultats totaux : {0}", "Risultati totali: {0}", "कुल निष्कर्ष: {0}", "总发现数：{0}", "Всего находок: {0}");
            Add(de, en, es, fr, it, hi, zh, ru, "main.log.title", "Live-Protokoll", "Live log", "Registro en vivo", "Journal en direct", "Log in tempo reale", "लाइव लॉग", "实时日志", "Живой журнал");
            Add(de, en, es, fr, it, hi, zh, ru, "main.logCount", "Einträge: {0}", "Entries: {0}", "Entradas: {0}", "Entrées : {0}", "Voci: {0}", "प्रविष्टियाँ: {0}", "条目：{0}", "Записей: {0}");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.select", "Auswahl", "Select", "Seleccionar", "Sélection", "Seleziona", "चयन", "选择", "Выбор");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.category", "Kategorie", "Category", "Categoría", "Catégorie", "Categoria", "श्रेणी", "类别", "Категория");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.mechanism", "Mechanismus", "Mechanism", "Mecanismo", "Mécanisme", "Meccanismo", "तंत्र", "机制", "Механизм");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.name", "Name", "Name", "Nombre", "Nom", "Nome", "नाम", "名称", "Имя");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.source", "Quelle/Pfad", "Source/path", "Origen/ruta", "Source/chemin", "Origine/percorso", "स्रोत/पथ", "来源/路径", "Источник/путь");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.target", "Befehl/Ziel", "Command/target", "Comando/destino", "Commande/cible", "Comando/destinazione", "कमांड/लक्ष्य", "命令/目标", "Команда/цель");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.userContext", "Benutzerkontext", "User context", "Contexto de usuario", "Contexte utilisateur", "Contesto utente", "उपयोगकर्ता संदर्भ", "用户上下文", "Контекст пользователя");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.startType", "Starttyp", "Start type", "Tipo de inicio", "Type de démarrage", "Tipo di avvio", "स्टार्ट प्रकार", "启动类型", "Тип запуска");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.signature", "Signaturstatus", "Signature status", "Estado de firma", "État de la signature", "Stato firma", "हस्ताक्षर स्थिति", "签名状态", "Статус подписи");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.publisher", "Herausgeber", "Publisher", "Editor", "Éditeur", "Editore", "प्रकाशक", "发布者", "Издатель");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.hash", "Hash", "Hash", "Hash", "Hash", "Hash", "हैश", "哈希", "Хэш");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.status", "Status", "Status", "Estado", "Statut", "Stato", "स्थिति", "状态", "Статус");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.risk", "Risikowertung", "Risk score", "Puntuación de riesgo", "Score de risque", "Punteggio di rischio", "जोखिम स्कोर", "风险评分", "Оценка риска");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.suggestedAction", "Vorgeschlagene Aktion", "Suggested action", "Acción sugerida", "Action suggérée", "Azione suggerita", "सुझाई गई कार्रवाई", "建议操作", "Предлагаемое действие");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.forceStatus", "Erzwingen/Schutz", "Force/protection", "Forzar/protección", "Forcer/protection", "Forza/protezione", "फोर्स/सुरक्षा", "强制/保护", "Принудительно/защита");
            Add(de, en, es, fr, it, hi, zh, ru, "main.grid.rationale", "Begründung", "Rationale", "Justificación", "Justification", "Motivazione", "तर्क", "说明", "Обоснование");

            Add(de, en, es, fr, it, hi, zh, ru, "review.windowTitle", "Änderungen prüfen", "Review changes", "Revisar cambios", "Vérifier les modifications", "Rivedi modifiche", "परिवर्तनों की समीक्षा", "审查更改", "Проверка изменений");
            Add(de, en, es, fr, it, hi, zh, ru, "review.header.title", "Änderungen vor dem Anwenden prüfen", "Review changes before applying", "Revisar los cambios antes de aplicar", "Vérifier les modifications avant application", "Rivedi le modifiche prima di applicarle", "लागू करने से पहले परिवर्तनों की समीक्षा करें", "在应用前审查更改", "Проверьте изменения перед применением");
            Add(de, en, es, fr, it, hi, zh, ru, "review.header.description", "Einträge abwählen, die beibehalten werden sollen. Notify-only Befunde bleiben unverändert, solange 'Erzwingen' nicht explizit aktiviert wird.", "Deselect entries that should be kept. Notify-only findings remain unchanged unless force is explicitly enabled.", "Deseleccione las entradas que deban conservarse. Los hallazgos solo de notificación permanecen sin cambios a menos que se active forzar explícitamente.", "Désélectionnez les entrées à conserver. Les résultats en notification seule restent inchangés tant que l'option forcer n'est pas explicitement activée.", "Deseleziona le voci da mantenere. I risultati solo notifica restano invariati finché l'opzione forza non viene abilitata esplicitamente.", "जिन प्रविष्टियों को रखना है उन्हें अनचेक करें। केवल-नोटिफ़ाई निष्कर्ष तब तक अपरिवर्तित रहते हैं जब तक Force स्पष्ट रूप से सक्षम न किया जाए।", "取消选择需要保留的条目。仅通知型发现会保持不变，除非明确启用强制。", "Снимите выделение с записей, которые нужно сохранить. Результаты только для уведомления останутся без изменений, пока принудительное действие явно не включено.");
            Add(de, en, es, fr, it, hi, zh, ru, "review.warning.description", "Warnung: Erzwingt der Benutzer notify-only Änderungen, kann Windows beschädigt, unbootbar oder dauerhaft zerstört werden. Durch die Schutzliste blockierte Windows-Komponenten bleiben selbst bei aktiviertem Erzwingen unveränderbar.", "Warning: forcing notify-only changes can damage Windows, make it unbootable, or destroy the installation. Windows components blocked by the protection list remain immutable even when force is enabled.", "Advertencia: forzar cambios solo de notificación puede dañar Windows, dejarlo sin arranque o destruir la instalación. Los componentes de Windows bloqueados por la lista de protección siguen sin poder modificarse incluso con forzar activado.", "Avertissement : forcer des modifications en notification seule peut endommager Windows, le rendre non amorçable ou détruire l'installation. Les composants Windows bloqués par la liste de protection restent inaltérables même si le forçage est activé.", "Avviso: forzare modifiche solo-notifica può danneggiare Windows, renderlo non avviabile o distruggere l'installazione. I componenti Windows bloccati dalla lista di protezione restano immutabili anche con la forzatura attiva.", "चेतावनी: केवल-नोटिफ़ाई बदलावों को Force करने से Windows क्षतिग्रस्त, unbootable या स्थायी रूप से नष्ट हो सकता है। सुरक्षा सूची द्वारा रोके गए Windows घटक Force सक्षम होने पर भी अपरिवर्तनीय रहते हैं।", "警告：强制执行仅通知类更改可能会损坏 Windows、导致无法启动，甚至破坏安装。即使启用强制，受保护列表阻止的 Windows 组件仍不可更改。", "Предупреждение: принудительное применение изменений только для уведомления может повредить Windows, сделать систему не загружаемой или разрушить установку. Компоненты Windows, заблокированные списком защиты, останутся неизменяемыми даже при включенном принуждении.");
            Add(de, en, es, fr, it, hi, zh, ru, "review.regular.title", "Reguläre Einträge", "Regular entries", "Entradas normales", "Entrées normales", "Voci normali", "सामान्य प्रविष्टियाँ", "常规条目", "Обычные записи");
            Add(de, en, es, fr, it, hi, zh, ru, "review.regular.description", "Diese Einträge sind automatisch bzw. reversibel anwendbar und können direkt für die Bereinigung freigegeben oder abgewählt werden.", "These entries are automatically or reversibly applicable and can be approved or deselected directly for cleanup.", "Estas entradas son aplicables de forma automática o reversible y pueden aprobarse o deseleccionarse directamente para la limpieza.", "Ces entrées sont applicables automatiquement ou de manière réversible et peuvent être approuvées ou désélectionnées directement pour le nettoyage.", "Queste voci sono applicabili automaticamente o in modo reversibile e possono essere approvate o deselezionate direttamente per la pulizia.", "ये प्रविष्टियाँ स्वचालित या रिवर्सिबल रूप से लागू की जा सकती हैं और सफाई के लिए सीधे अनुमोदित या हटाई जा सकती हैं।", "这些条目可自动或可逆地应用，可直接批准或取消选择以执行清理。", "Эти записи могут применяться автоматически или обратимо и могут быть напрямую одобрены или сняты с выбора для очистки.");
            Add(de, en, es, fr, it, hi, zh, ru, "review.regular.empty", "Keine regulären Einträge in der aktuellen Auswahl.", "No regular entries in the current selection.", "No hay entradas normales en la selección actual.", "Aucune entrée normale dans la sélection actuelle.", "Nessuna voce normale nella selezione corrente.", "वर्तमान चयन में कोई सामान्य प्रविष्टि नहीं है।", "当前选择中没有常规条目。", "В текущем выборе нет обычных записей.");
            Add(de, en, es, fr, it, hi, zh, ru, "review.forceEligible.title", "Erzwingen nach Warnung möglich", "Force possible after warning", "Se puede forzar tras la advertencia", "Forçage possible après avertissement", "Forzatura possibile dopo avviso", "चेतावनी के बाद Force संभव", "警告后可强制", "Можно принудительно после предупреждения");
            Add(de, en, es, fr, it, hi, zh, ru, "review.forceEligible.description", "Diese Einträge sind standardmäßig notify-only, können bei Bedarf aber nach ausdrücklicher Warnung erzwungen angewendet werden.", "These entries are notify-only by default, but can be force-applied after an explicit warning if needed.", "Estas entradas son solo notificación de forma predeterminada, pero pueden aplicarse de forma forzada tras una advertencia explícita si es necesario.", "Ces entrées sont en notification seule par défaut, mais peuvent être appliquées de force après un avertissement explicite si nécessaire.", "Queste voci sono solo notifica per impostazione predefinita, ma possono essere applicate forzatamente dopo un avviso esplicito se necessario.", "ये प्रविष्टियाँ डिफ़ॉल्ट रूप से केवल सूचना हैं, लेकिन आवश्यकता होने पर स्पष्ट चेतावनी के बाद इन्हें Force किया जा सकता है।", "这些条目默认仅通知，但在需要时可在明确警告后强制应用。", "Эти записи по умолчанию работают только как уведомление, но при необходимости могут быть применены принудительно после явного предупреждения.");
            Add(de, en, es, fr, it, hi, zh, ru, "review.forceEligible.empty", "Keine erzwingbaren Warn-Einträge in der aktuellen Auswahl.", "No force-eligible warning entries in the current selection.", "No hay entradas de advertencia forzables en la selección actual.", "Aucune entrée d'avertissement pouvant être forcée dans la sélection actuelle.", "Nessuna voce di avviso forzabile nella selezione corrente.", "वर्तमान चयन में कोई Force-योग्य चेतावनी प्रविष्टि नहीं है।", "当前选择中没有可强制的警告条目。", "В текущем выборе нет предупреждающих записей, которые можно принудительно применить.");
            Add(de, en, es, fr, it, hi, zh, ru, "review.scanOnly.title", "Scan-only / Notify-only", "Scan-only / notify-only", "Solo escaneo / solo notificación", "Analyse seule / notification seule", "Solo scansione / solo notifica", "केवल स्कैन / केवल सूचना", "仅扫描 / 仅通知", "Только сканирование / только уведомление");
            Add(de, en, es, fr, it, hi, zh, ru, "review.scanOnly.description", "Diese Einträge sind nur für Scan/Benachrichtigung vorgesehen und können nicht erzwungen angewendet werden. Sie bleiben daher rein informativ separat aufgeführt.", "These entries are scan/notify-only and cannot be force-applied. They therefore remain listed separately for informational purposes.", "Estas entradas son solo de escaneo/notificación y no pueden aplicarse de forma forzada. Por ello siguen mostrándose por separado de forma informativa.", "Ces entrées sont réservées à l'analyse/notification et ne peuvent pas être appliquées de force. Elles restent donc listées séparément à titre informatif.", "Queste voci sono solo scansione/notifica e non possono essere applicate forzatamente. Restano quindi elencate separatamente a scopo informativo.", "ये प्रविष्टियाँ केवल स्कैन/सूचना के लिए हैं और इन्हें Force लागू नहीं किया जा सकता। इसलिए ये केवल जानकारी के लिए अलग सूचीबद्ध रहती हैं।", "这些条目仅用于扫描/通知，不能被强制应用，因此会继续单独列出供参考。", "Эти записи предназначены только для сканирования/уведомления и не могут быть применены принудительно. Поэтому они остаются в отдельном информационном списке.");
            Add(de, en, es, fr, it, hi, zh, ru, "review.scanOnly.empty", "Keine scan-only Einträge in der aktuellen Auswahl.", "No scan-only entries in the current selection.", "No hay entradas de solo escaneo en la selección actual.", "Aucune entrée d'analyse seule dans la sélection actuelle.", "Nessuna voce solo scansione nella selezione corrente.", "वर्तमान चयन में कोई केवल-स्कैन प्रविष्टि नहीं है।", "当前选择中没有仅扫描条目。", "В текущем выборе нет записей только для сканирования.");
            Add(de, en, es, fr, it, hi, zh, ru, "review.footer.description", "Nur die hier freigegebenen Einträge werden nach dem Backup angewendet. Notify-only Befunde benötigen zusätzlich den Force-Haken; blockierte Windows-Komponenten bleiben unveränderbar.", "Only the entries approved here are applied after backup. Notify-only findings also require the force checkbox; blocked Windows components remain immutable.", "Solo se aplicarán después de la copia de seguridad las entradas aprobadas aquí. Los hallazgos solo de notificación también requieren la casilla Forzar; los componentes bloqueados de Windows siguen siendo inmutables.", "Seules les entrées approuvées ici sont appliquées après la sauvegarde. Les résultats en notification seule nécessitent aussi la case forcer ; les composants Windows bloqués restent immuables.", "Solo le voci approvate qui vengono applicate dopo il backup. I risultati solo notifica richiedono anche la casella forza; i componenti Windows bloccati restano immutabili.", "केवल यहाँ अनुमोदित प्रविष्टियाँ ही बैकअप के बाद लागू की जाती हैं। केवल-नोटिफ़ाई निष्कर्षों के लिए Force चेकबॉक्स भी आवश्यक है; अवरुद्ध Windows घटक अपरिवर्तनीय रहते हैं।", "只有在此处批准的条目才会在备份后应用。仅通知类发现还需要勾选强制；被阻止的 Windows 组件仍不可更改。", "После резервного копирования применяются только одобренные здесь записи. Для результатов только уведомления также требуется флажок принудительного действия; заблокированные компоненты Windows остаются неизменяемыми.");
            Add(de, en, es, fr, it, hi, zh, ru, "review.button.apply", "Backup und Änderungen starten", "Start backup and changes", "Iniciar copia y cambios", "Démarrer la sauvegarde et les modifications", "Avvia backup e modifiche", "बैकअप और बदलाव शुरू करें", "开始备份并应用更改", "Запустить резервное копирование и изменения");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.apply", "Ändern", "Change", "Cambiar", "Modifier", "Modifica", "बदलें", "更改", "Изменить");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.force", "Erzwingen", "Force", "Forzar", "Forcer", "Forza", "बलपूर्वक", "强制", "Принудительно");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.mode", "Modus", "Mode", "Modo", "Mode", "Modalità", "मोड", "模式", "Режим");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.effectiveAction", "Effektive Aktion", "Effective action", "Acción efectiva", "Action effective", "Azione effettiva", "प्रभावी कार्रवाई", "实际操作", "Эффективное действие");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.category", "Kategorie", "Category", "Categoría", "Catégorie", "Categoria", "श्रेणी", "类别", "Категория");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.mechanism", "Mechanismus", "Mechanism", "Mecanismo", "Mécanisme", "Meccanismo", "तंत्र", "机制", "Механизм");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.name", "Name", "Name", "Nombre", "Nom", "Nome", "नाम", "名称", "Имя");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.source", "Quelle/Pfad", "Source/path", "Origen/ruta", "Source/chemin", "Origine/percorso", "स्रोत/पथ", "来源/路径", "Источник/путь");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.target", "Befehl/Ziel", "Command/target", "Comando/destino", "Commande/cible", "Comando/destinazione", "कमांड/लक्ष्य", "命令/目标", "Команда/цель");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.userContext", "Benutzerkontext", "User context", "Contexto de usuario", "Contexte utilisateur", "Contesto utente", "उपयोगकर्ता संदर्भ", "用户上下文", "Контекст пользователя");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.risk", "Risiko", "Risk", "Riesgo", "Risque", "Rischio", "जोखिम", "风险", "Риск");
            Add(de, en, es, fr, it, hi, zh, ru, "review.column.forceState", "Force-Status", "Force status", "Estado de forzado", "État du forçage", "Stato forzatura", "फोर्स स्थिति", "强制状态", "Статус принуждения");
            Add(de, en, es, fr, it, hi, zh, ru, "review.dryRun.enabled", "Dry-Run ist aktiv. Es wird weiterhin ein frisches Backup erfasst, aber es werden keine Änderungen geschrieben.", "Dry run is active. A fresh backup is still captured, but no changes are written.", "La simulación está activa. Se sigue capturando una copia nueva, pero no se escriben cambios.", "La simulation est active. Une nouvelle sauvegarde est toujours capturée, mais aucune modification n'est écrite.", "La simulazione è attiva. Viene comunque acquisito un nuovo backup, ma nessuna modifica viene scritta.", "ड्राइ रन सक्रिय है। एक नया बैकअप फिर भी लिया जाता है, लेकिन कोई बदलाव नहीं लिखा जाता।", "演练模式已启用。仍会捕获新的备份，但不会写入任何更改。", "Пробный запуск активен. Свежая резервная копия все равно создается, но изменения не записываются.");
            Add(de, en, es, fr, it, hi, zh, ru, "review.dryRun.disabled", "Vor allen freigegebenen Änderungen wird ein frisches Backup erzeugt. Danach werden nur die in diesem Dialog bestätigten Einträge angewendet.", "A fresh backup is created before all approved changes. Afterwards, only the entries confirmed in this dialog are applied.", "Se crea una copia nueva antes de todos los cambios aprobados. Después, solo se aplican las entradas confirmadas en este diálogo.", "Une nouvelle sauvegarde est créée avant toutes les modifications approuvées. Ensuite, seules les entrées confirmées dans cette boîte de dialogue sont appliquées.", "Viene creato un nuovo backup prima di tutte le modifiche approvate. Successivamente vengono applicate solo le voci confermate in questa finestra.", "सभी स्वीकृत परिवर्तनों से पहले एक नया बैकअप बनाया जाता है। उसके बाद केवल इसी डायलॉग में पुष्टि की गई प्रविष्टियाँ लागू की जाती हैं।", "所有已批准的更改之前都会创建新的备份。之后仅应用此对话框中确认的条目。", "Перед всеми одобренными изменениями создается свежая резервная копия. Затем применяются только записи, подтвержденные в этом диалоге.");

            Add(de, en, es, fr, it, hi, zh, ru, "cleanupSummary.windowTitle", "Bereinigung mit Fehlern abgeschlossen", "Cleanup completed with errors", "Limpieza completada con errores", "Nettoyage terminé avec des erreurs", "Pulizia completata con errori", "त्रुटियों के साथ सफाई पूरी हुई", "清理已完成，但有错误", "Очистка завершена с ошибками");
            Add(de, en, es, fr, it, hi, zh, ru, "cleanupSummary.header.description", "Die Bereinigung wurde fortgesetzt, aber einzelne Schritte konnten nicht erfolgreich abgeschlossen werden.", "Cleanup continued, but some individual steps could not be completed successfully.", "La limpieza continuó, pero algunos pasos individuales no pudieron completarse correctamente.", "Le nettoyage s'est poursuivi, mais certaines étapes n'ont pas pu être terminées avec succès.", "La pulizia è proseguita, ma alcuni passaggi non sono stati completati con successo.", "सफाई जारी रही, लेकिन कुछ चरण सफलतापूर्वक पूरे नहीं हो सके।", "清理已继续进行，但某些单独步骤未能成功完成。", "Очистка продолжилась, но некоторые отдельные шаги не удалось завершить успешно.");
            Add(de, en, es, fr, it, hi, zh, ru, "cleanupSummary.footer.description", "Die Fehler wurden zusätzlich ins Log geschrieben. Falls einzelne Einträge nicht bereinigt wurden, können sie so gezielt nachbearbeitet werden.", "The errors were also written to the log. If individual entries were not cleaned up, they can be handled manually afterwards.", "Los errores también se escribieron en el registro. Si algunas entradas no se limpiaron, pueden tratarse manualmente después.", "Les erreurs ont également été écrites dans le journal. Si certaines entrées n'ont pas été nettoyées, elles peuvent être traitées manuellement ensuite.", "Gli errori sono stati scritti anche nel log. Se alcune voci non sono state pulite, possono essere gestite manualmente in seguito.", "त्रुटियाँ लॉग में भी लिखी गई हैं। यदि कुछ प्रविष्टियाँ साफ़ नहीं हुईं, तो उन्हें बाद में मैन्युअल रूप से संभाला जा सकता है।", "错误也已写入日志。如果某些条目未被清理，可在之后手动处理。", "Ошибки также записаны в журнал. Если отдельные записи не были очищены, их можно обработать вручную позже.");
            Add(de, en, es, fr, it, hi, zh, ru, "cleanupSummary.errorHeading.single", "Folgender Fehler ist während der Bereinigung aufgetreten:", "The following error occurred during cleanup:", "Se produjo el siguiente error durante la limpieza:", "L'erreur suivante s'est produite pendant le nettoyage :", "Si è verificato il seguente errore durante la pulizia:", "सफाई के दौरान निम्न त्रुटि हुई:", "清理过程中发生以下错误：", "Во время очистки произошла следующая ошибка:");
            Add(de, en, es, fr, it, hi, zh, ru, "cleanupSummary.errorHeading.plural", "Folgende Fehler sind während der Bereinigung aufgetreten:", "The following errors occurred during cleanup:", "Se produjeron los siguientes errores durante la limpieza:", "Les erreurs suivantes se sont produites pendant le nettoyage :", "Si sono verificati i seguenti errori durante la pulizia:", "सफाई के दौरान निम्न त्रुटियाँ हुईं:", "清理过程中发生以下错误：", "Во время очистки произошли следующие ошибки:");

            Add(de, en, es, fr, it, hi, zh, ru, "dialog.noSelection.title", "Keine Auswahl", "No selection", "Sin selección", "Aucune sélection", "Nessuna selezione", "कोई चयन नहीं", "没有选择", "Нет выбора");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.backup.noSelection", "Für das Backup sind keine sicher anwendbaren Befunde ausgewählt.", "No safely applicable findings are selected for backup.", "No hay hallazgos aplicables de forma segura seleccionados para la copia de seguridad.", "Aucun résultat applicable en toute sécurité n'est sélectionné pour la sauvegarde.", "Nessun risultato applicabile in sicurezza è selezionato per il backup.", "बैकअप के लिए सुरक्षित रूप से लागू किए जा सकने वाले कोई निष्कर्ष चयनित नहीं हैं।", "未选择可安全应用并用于备份的发现。", "Для резервного копирования не выбраны безопасно применимые находки.");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.backup.savedAt", "Backup-Manifest gespeichert unter:\n{0}", "Backup manifest saved to:\n{0}", "Manifiesto de copia guardado en:\n{0}", "Manifeste de sauvegarde enregistré sous :\n{0}", "Manifest del backup salvato in:\n{0}", "बैकअप मैनिफेस्ट यहाँ सहेजा गया:\n{0}", "备份清单已保存到：\n{0}", "Манифест резервной копии сохранен в:\n{0}");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.backup.createdTitle", "Backup erstellt", "Backup created", "Copia creada", "Sauvegarde créée", "Backup creato", "बैकअप बनाया गया", "备份已创建", "Резервная копия создана");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.backup.createdWithoutRestorePointTitle", "Backup erstellt, aber ohne verifizierten Wiederherstellungspunkt", "Backup created, but without a verified restore point", "Copia creada, pero sin un punto de restauración verificado", "Sauvegarde créée, mais sans point de restauration vérifié", "Backup creato, ma senza un punto di ripristino verificato", "बैकअप बनाया गया, लेकिन सत्यापित रिस्टोर पॉइंट के बिना", "备份已创建，但没有经过验证的还原点", "Резервная копия создана, но без подтвержденной точки восстановления");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.review.noSelection", "Es sind keine Autorun- oder Dienstbefunde für den Änderungsdialog ausgewählt.", "No autorun or service findings are selected for the change review dialog.", "No hay hallazgos de autoarranque o servicios seleccionados para el diálogo de revisión de cambios.", "Aucun résultat d'exécution automatique ou de service n'est sélectionné pour la boîte de dialogue de révision.", "Nessun risultato di avvio automatico o servizio è selezionato per la finestra di revisione delle modifiche.", "चेंज रिव्यू डायलॉग के लिए कोई ऑटोरन या सेवा निष्कर्ष चयनित नहीं हैं।", "未为更改审查对话框选择任何自启动或服务发现。", "Для диалога проверки изменений не выбраны находки автозапуска или служб.");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.review.noChangesTitle", "Keine freigegebenen Änderungen", "No approved changes", "No hay cambios aprobados", "Aucune modification approuvée", "Nessuna modifica approvata", "कोई स्वीकृत परिवर्तन नहीं", "没有已批准的更改", "Нет одобренных изменений");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.review.noChanges", "Es wurden keine automatisch anwendbaren oder explizit erzwungenen Änderungen freigegeben. Notify-only Befunde benötigen den Force-Haken; geschützte Windows-Komponenten bleiben blockiert.", "No automatically applicable or explicitly forced changes were approved. Notify-only findings require the force checkbox; protected Windows components remain blocked.", "No se aprobaron cambios aplicables automáticamente ni forzados explícitamente. Los hallazgos solo de notificación requieren la casilla Forzar; los componentes protegidos de Windows siguen bloqueados.", "Aucune modification applicable automatiquement ou explicitement forcée n'a été approuvée. Les résultats en notification seule nécessitent la case forcer ; les composants Windows protégés restent bloqués.", "Nessuna modifica applicabile automaticamente o forzata esplicitamente è stata approvata. I risultati solo notifica richiedono la casella forza; i componenti Windows protetti restano bloccati.", "कोई स्वचालित रूप से लागू या स्पष्ट रूप से Force किए गए परिवर्तन स्वीकृत नहीं हुए। केवल-नोटिफ़ाई निष्कर्षों के लिए Force चेकबॉक्स आवश्यक है; सुरक्षित Windows घटक अवरुद्ध रहते हैं।", "没有批准任何可自动应用或显式强制的更改。仅通知类发现需要勾选强制；受保护的 Windows 组件仍会被阻止。", "Не было одобрено ни автоматически применимых, ни явно принудительных изменений. Для результатов только уведомления требуется флажок принудительного действия; защищенные компоненты Windows останутся заблокированными.");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.forceConfirm.title", "Erzwungene Änderung bestätigen", "Confirm forced change", "Confirmar cambio forzado", "Confirmer la modification forcée", "Conferma modifica forzata", "फ़ोर्स किए गए परिवर्तन की पुष्टि", "确认强制更改", "Подтвердить принудительное изменение");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.forceConfirm.message", "Erzwungene Änderungen an notify-only Elementen können Windows beschädigen, unbootbar machen oder die Installation zerstören. Auch mit Backup erfolgt das auf eigenes Risiko. Wirklich fortfahren?", "Forced changes to notify-only items can damage Windows, make it unbootable, or destroy the installation. Even with a backup, this remains at your own risk. Continue anyway?", "Los cambios forzados en elementos solo de notificación pueden dañar Windows, dejarlo sin arranque o destruir la instalación. Incluso con copia de seguridad, esto sigue siendo bajo su propio riesgo. ¿Continuar de todos modos?", "Les modifications forcées sur des éléments en notification seule peuvent endommager Windows, le rendre non amorçable ou détruire l'installation. Même avec une sauvegarde, cela reste à vos risques. Continuer quand même ?", "Le modifiche forzate agli elementi solo notifica possono danneggiare Windows, renderlo non avviabile o distruggere l'installazione. Anche con un backup, il rischio resta a tuo carico. Continuare comunque?", "केवल-नोटिफ़ाई आइटमों पर Force किए गए बदलाव Windows को नुकसान पहुँचा सकते हैं, उसे unbootable बना सकते हैं या इंस्टॉलेशन नष्ट कर सकते हैं। बैकअप होने पर भी जोखिम आपका ही रहेगा। फिर भी जारी रखें?", "对仅通知项执行强制更改可能会损坏 Windows、导致无法启动，甚至破坏安装。即使有备份，风险仍由您自行承担。仍要继续吗？", "Принудительные изменения элементов только для уведомления могут повредить Windows, сделать систему не загружаемой или разрушить установку. Даже при наличии резервной копии риск остается на вашей стороне. Все равно продолжить?");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.highRisk.title", "High-Risk-Bestätigung", "High-risk confirmation", "Confirmación de alto riesgo", "Confirmation de risque élevé", "Conferma ad alto rischio", "उच्च-जोखिम पुष्टि", "高风险确认", "Подтверждение высокого риска");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.highRisk.message", "High kann viele optionale Dienste deaktivieren. Es wird weiterhin eine harte Schutzliste genutzt, aber Fehlklassifikationen sind möglich. Wirklich fortfahren?", "High can disable many optional services. A hard protection list is still used, but misclassifications are possible. Continue anyway?", "High puede desactivar muchos servicios opcionales. Se sigue usando una lista de protección estricta, pero son posibles las clasificaciones erróneas. ¿Continuar de todos modos?", "Le niveau High peut désactiver de nombreux services optionnels. Une liste de protection stricte est toujours utilisée, mais des erreurs de classification restent possibles. Continuer quand même ?", "High può disattivare molti servizi opzionali. Viene comunque usata una lista di protezione rigida, ma sono possibili errori di classificazione. Continuare comunque?", "High कई वैकल्पिक सेवाओं को अक्षम कर सकता है। सख्त सुरक्षा सूची फिर भी उपयोग में है, लेकिन गलत वर्गीकरण संभव है। फिर भी जारी रखें?", "High 可能会禁用许多可选服务。仍会使用严格保护列表，但仍可能出现误分类。仍要继续吗？", "Уровень High может отключить многие необязательные службы. Жесткий список защиты все равно используется, но возможны ошибочные классификации. Все равно продолжить?");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.restorePointMissing.title", "Wiederherstellungspunkt fehlt", "Restore point missing", "Falta punto de restauración", "Point de restauration manquant", "Punto di ripristino mancante", "रिस्टोर पॉइंट नहीं है", "缺少还原点", "Отсутствует точка восстановления");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.restorePointMissing.continueQuestion", "Trotzdem fortfahren?", "Continue anyway?", "¿Continuar de todos modos?", "Continuer quand même ?", "Continuare comunque?", "फिर भी जारी रखें?", "仍要继续吗？", "Все равно продолжить?");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.cleanup.completedTitle", "Bereinigung abgeschlossen", "Cleanup completed", "Limpieza completada", "Nettoyage terminé", "Pulizia completata", "सफाई पूरी हुई", "清理完成", "Очистка завершена");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.cleanup.completedMessage", "Die Bereinigung ist abgeschlossen. Bitte trennen Sie den PC kurzzeitig vom Strom, um eine erneute Aktivierung von Viren und Troyanern beim Herunterfahren des PCs zu verhindern.", "Cleanup is complete. Please disconnect the PC from power briefly to prevent viruses and trojans from reactivating when the PC is shut down.", "La limpieza ha finalizado. Desconecte brevemente el PC de la corriente para evitar una reactivación de virus y troyanos al apagarlo.", "Le nettoyage est terminé. Veuillez débrancher brièvement le PC de l'alimentation afin d'éviter une réactivation des virus et chevaux de Troie lors de l'arrêt du PC.", "La pulizia è terminata. Scollega brevemente il PC dall'alimentazione per evitare una riattivazione di virus e trojan durante lo spegnimento.", "सफाई पूरी हो गई है। पीसी बंद करते समय वायरस और ट्रोजन के दोबारा सक्रिय होने से रोकने के लिए कृपया पीसी को थोड़ी देर के लिए बिजली से अलग करें।", "清理已完成。请短暂断开电脑电源，以防在关机时病毒和木马再次激活。", "Очистка завершена. Пожалуйста, ненадолго отключите ПК от питания, чтобы предотвратить повторную активацию вирусов и троянов при выключении компьютера.");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.restore.openTitle", "Backup-Manifest auswählen", "Select backup manifest", "Seleccionar manifiesto de copia", "Sélectionner le manifeste de sauvegarde", "Seleziona manifest di backup", "बैकअप मैनिफेस्ट चुनें", "选择备份清单", "Выберите манифест резервной копии");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.restore.openFilter", "Botkiller Backup (*.json)|*.json|Alle Dateien (*.*)|*.*", "Botkiller backup (*.json)|*.json|All files (*.*)|*.*", "Copia de Botkiller (*.json)|*.json|Todos los archivos (*.*)|*.*", "Sauvegarde Botkiller (*.json)|*.json|Tous les fichiers (*.*)|*.*", "Backup Botkiller (*.json)|*.json|Tutti i file (*.*)|*.*", "Botkiller बैकअप (*.json)|*.json|सभी फ़ाइलें (*.*)|*.*", "Botkiller 备份 (*.json)|*.json|所有文件 (*.*)|*.*", "Резервная копия Botkiller (*.json)|*.json|Все файлы (*.*)|*.*");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.restore.confirmTitle", "Wiederherstellen", "Restore", "Restaurar", "Restaurer", "Ripristina", "पुनर्स्थापित करें", "还原", "Восстановить");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.restore.confirmMessage", "Die im Manifest beschriebenen Zustände werden wiederhergestellt. Fortfahren?", "The states described in the manifest will be restored. Continue?", "Se restaurarán los estados descritos en el manifiesto. ¿Continuar?", "Les états décrits dans le manifeste seront restaurés. Continuer ?", "Gli stati descritti nel manifest verranno ripristinati. Continuare?", "मैनिफेस्ट में वर्णित स्थितियाँ पुनर्स्थापित की जाएँगी। जारी रखें?", "将恢复清单中描述的状态。是否继续？", "Состояния, описанные в манифесте, будут восстановлены. Продолжить?");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.export.title", "Bericht exportieren", "Export report", "Exportar informe", "Exporter le rapport", "Esporta rapporto", "रिपोर्ट निर्यात करें", "导出报告", "Экспортировать отчет");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.export.filter", "JSON (*.json)|*.json", "JSON (*.json)|*.json", "JSON (*.json)|*.json", "JSON (*.json)|*.json", "JSON (*.json)|*.json", "JSON (*.json)|*.json", "JSON (*.json)|*.json", "JSON (*.json)|*.json");
            Add(de, en, es, fr, it, hi, zh, ru, "dialog.export.filePrefix", "Botkiller-Report-", "Botkiller-Report-", "Informe-Botkiller-", "Rapport-Botkiller-", "Rapporto-Botkiller-", "Botkiller-रिपोर्ट-", "Botkiller-报告-", "Отчет-Botkiller-");

            Add(de, en, es, fr, it, hi, zh, ru, "status.ready", "Bereit. Änderungen werden nach Vorschau, Backup und Bestätigung direkt angewendet.", "Ready. Changes are applied directly after review, backup, and confirmation.", "Listo. Los cambios se aplican directamente después de la revisión, la copia de seguridad y la confirmación.", "Prêt. Les modifications sont appliquées directement après vérification, sauvegarde et confirmation.", "Pronto. Le modifiche vengono applicate direttamente dopo revisione, backup e conferma.", "तैयार। समीक्षा, बैकअप और पुष्टि के बाद परिवर्तन सीधे लागू किए जाते हैं।", "就绪。更改会在审查、备份和确认后直接应用。", "Готово. Изменения применяются сразу после проверки, резервного копирования и подтверждения.");
            Add(de, en, es, fr, it, hi, zh, ru, "status.scanCompleted", "Scan abgeschlossen. {0} Befunde, davon {1} ausgewählt.", "Scan completed. {0} findings, {1} selected.", "Escaneo completado. {0} hallazgos, {1} seleccionados.", "Analyse terminée. {0} résultats, {1} sélectionnés.", "Scansione completata. {0} risultati, {1} selezionati.", "स्कैन पूरा हुआ। {0} निष्कर्ष, जिनमें से {1} चयनित हैं।", "扫描完成。共 {0} 个发现，其中已选择 {1} 个。", "Сканирование завершено. Найдено {0}, выбрано {1}.");
            Add(de, en, es, fr, it, hi, zh, ru, "status.backupCreated", "Backup erstellt: {0}", "Backup created: {0}", "Copia creada: {0}", "Sauvegarde créée : {0}", "Backup creato: {0}", "बैकअप बनाया गया: {0}", "备份已创建：{0}", "Резервная копия создана: {0}");
            Add(de, en, es, fr, it, hi, zh, ru, "status.restorePointMissingCanceled", "Abgebrochen: kein verifizierter Wiederherstellungspunkt.", "Canceled: no verified restore point.", "Cancelado: no hay punto de restauración verificado.", "Annulé : aucun point de restauration vérifié.", "Annullato: nessun punto di ripristino verificato.", "रद्द किया गया: कोई सत्यापित रिस्टोर पॉइंट नहीं।", "已取消：没有经过验证的还原点。", "Отменено: нет подтвержденной точки восстановления.");
            Add(de, en, es, fr, it, hi, zh, ru, "status.dryRunCompletedWithErrors", "Dry-Run mit {0} Fehler(n) abgeschlossen.", "Dry run completed with {0} error(s).", "Simulación completada con {0} error(es).", "Simulation terminée avec {0} erreur(s).", "Simulazione completata con {0} errore/i.", "ड्राइ रन {0} त्रुटि के साथ पूरा हुआ।", "演练已完成，出现 {0} 个错误。", "Пробный запуск завершен с ошибками: {0}.");
            Add(de, en, es, fr, it, hi, zh, ru, "status.cleanupCompletedWithErrors", "Bereinigung teilweise abgeschlossen. {0} Fehler sind aufgetreten.", "Cleanup partially completed. {0} errors occurred.", "Limpieza completada parcialmente. Se produjeron {0} errores.", "Nettoyage partiellement terminé. {0} erreurs se sont produites.", "Pulizia completata parzialmente. Si sono verificati {0} errori.", "सफाई आंशिक रूप से पूरी हुई। {0} त्रुटियाँ हुईं।", "清理部分完成。发生了 {0} 个错误。", "Очистка выполнена частично. Произошло ошибок: {0}.");
            Add(de, en, es, fr, it, hi, zh, ru, "status.dryRunCompleted", "Dry-Run abgeschlossen. Keine Änderungen geschrieben.", "Dry run completed. No changes were written.", "Simulación completada. No se escribieron cambios.", "Simulation terminée. Aucune modification n'a été écrite.", "Simulazione completata. Nessuna modifica è stata scritta.", "ड्राइ रन पूरा हुआ। कोई बदलाव नहीं लिखे गए।", "演练完成。未写入任何更改。", "Пробный запуск завершен. Изменения не записаны.");
            Add(de, en, es, fr, it, hi, zh, ru, "status.applyCompleted", "Änderungen angewendet. Wiederherstellung über das Backup-Manifest möglich.", "Changes applied. Recovery is possible through the backup manifest.", "Cambios aplicados. Es posible recuperar mediante el manifiesto de copia.", "Modifications appliquées. La récupération est possible via le manifeste de sauvegarde.", "Modifiche applicate. Il ripristino è possibile tramite il manifest di backup.", "परिवर्तन लागू हो गए। बैकअप मैनिफेस्ट के माध्यम से पुनर्प्राप्ति संभव है।", "更改已应用。可通过备份清单进行恢复。", "Изменения применены. Восстановление возможно через манифест резервной копии.");
            Add(de, en, es, fr, it, hi, zh, ru, "status.restoreCompleted", "Wiederherstellung abgeschlossen.", "Restore completed.", "Restauración completada.", "Restauration terminée.", "Ripristino completato.", "पुनर्स्थापन पूरा हुआ।", "还原完成。", "Восстановление завершено.");
            Add(de, en, es, fr, it, hi, zh, ru, "status.reportExported", "Bericht exportiert: {0}", "Report exported: {0}", "Informe exportado: {0}", "Rapport exporté : {0}", "Rapporto esportato: {0}", "रिपोर्ट निर्यात की गई: {0}", "报告已导出：{0}", "Отчет экспортирован: {0}");
            Add(de, en, es, fr, it, hi, zh, ru, "status.cancelRequested", "Abbruch angefordert...", "Cancellation requested...", "Cancelación solicitada...", "Annulation demandée...", "Annullamento richiesto...", "रद्द करने का अनुरोध...", "已请求取消...", "Запрошена отмена...");
            Add(de, en, es, fr, it, hi, zh, ru, "status.operationCanceled", "Vorgang abgebrochen.", "Operation canceled.", "Operación cancelada.", "Opération annulée.", "Operazione annullata.", "ऑपरेशन रद्द किया गया।", "操作已取消。", "Операция отменена.");

            Add(de, en, es, fr, it, hi, zh, ru, "error.scanFailed", "Scan fehlgeschlagen", "Scan failed", "Escaneo fallido", "Échec de l'analyse", "Scansione non riuscita", "स्कैन विफल", "扫描失败", "Сканирование не удалось");
            Add(de, en, es, fr, it, hi, zh, ru, "error.backupFailed", "Backup fehlgeschlagen", "Backup failed", "Error de copia de seguridad", "Échec de la sauvegarde", "Backup non riuscito", "बैकअप विफल", "备份失败", "Сбой резервного копирования");
            Add(de, en, es, fr, it, hi, zh, ru, "error.applyFailed", "Änderungen konnten nicht angewendet werden", "Changes could not be applied", "No se pudieron aplicar los cambios", "Les modifications n'ont pas pu être appliquées", "Impossibile applicare le modifiche", "परिवर्तन लागू नहीं किए जा सके", "无法应用更改", "Не удалось применить изменения");
            Add(de, en, es, fr, it, hi, zh, ru, "error.restoreFailed", "Wiederherstellung fehlgeschlagen", "Restore failed", "Restauración fallida", "Échec de la restauration", "Ripristino non riuscito", "पुनर्स्थापन विफल", "还原失败", "Сбой восстановления");
            Add(de, en, es, fr, it, hi, zh, ru, "error.exportFailed", "Berichtsexport fehlgeschlagen", "Report export failed", "Error al exportar el informe", "Échec de l'export du rapport", "Esportazione rapporto non riuscita", "रिपोर्ट निर्यात विफल", "导出报告失败", "Сбой экспорта отчета");

            Add(de, en, es, fr, it, hi, zh, ru, "cleanup.error.service", "Dienst", "Service", "Servicio", "Service", "Servizio", "सेवा", "服务", "Служба");
            Add(de, en, es, fr, it, hi, zh, ru, "cleanup.error.entry", "Eintrag", "Entry", "Entrada", "Entrée", "Voce", "प्रविष्टि", "条目", "Запись");
            Add(de, en, es, fr, it, hi, zh, ru, "cleanup.error.autorun", "Autorun", "Autorun", "Autorun", "Autorun", "Autorun", "ऑटोरन", "自启动", "Автозапуск");
            Add(de, en, es, fr, it, hi, zh, ru, "cleanup.error.unknownEntry", "Unbekannter Eintrag", "Unknown entry", "Entrada desconocida", "Entrée inconnue", "Voce sconosciuta", "अज्ञात प्रविष्टि", "未知条目", "Неизвестная запись");
            Add(de, en, es, fr, it, hi, zh, ru, "cleanup.error.message", "{0} \"{1}\"{2} konnte nicht bereinigt werden: {3}", "{0} \"{1}\"{2} could not be cleaned up: {3}", "No se pudo limpiar {0} \"{1}\"{2}: {3}", "{0} \"{1}\"{2} n'a pas pu être nettoyé : {3}", "Impossibile pulire {0} \"{1}\"{2}: {3}", "{0} \"{1}\"{2} साफ़ नहीं किया जा सका: {3}", "无法清理 {0} \"{1}\"{2}：{3}", "Не удалось очистить {0} \"{1}\"{2}: {3}");

            Add(de, en, es, fr, it, hi, zh, ru, "review.mode.safe", "Automatisch / reversibel", "Automatic / reversible", "Automático / reversible", "Automatique / réversible", "Automatico / reversibile", "स्वचालित / रिवर्सिबल", "自动 / 可逆", "Автоматически / обратимо");
            Add(de, en, es, fr, it, hi, zh, ru, "review.mode.notifyOnly", "Notify-only", "Notify-only", "Solo notificación", "Notification seule", "Solo notifica", "केवल सूचना", "仅通知", "Только уведомление");
            Add(de, en, es, fr, it, hi, zh, ru, "review.forceState.notRequired", "Nicht erforderlich", "Not required", "No requerido", "Non requis", "Non richiesto", "आवश्यक नहीं", "不需要", "Не требуется");
            Add(de, en, es, fr, it, hi, zh, ru, "review.forceState.allowed", "Erzwingen nach Warnung möglich", "Force possible after warning", "Se puede forzar tras la advertencia", "Forçage possible après avertissement", "Forzatura possibile dopo avviso", "चेतावनी के बाद Force संभव", "警告后可强制", "Можно принудительно после предупреждения");
            Add(de, en, es, fr, it, hi, zh, ru, "review.action.keep", "Beibehalten", "Keep", "Mantener", "Conserver", "Mantieni", "रखें", "保留", "Оставить");
            Add(de, en, es, fr, it, hi, zh, ru, "review.action.applyAfterBackup", "Nach Backup anwenden", "Apply after backup", "Aplicar después de la copia", "Appliquer après sauvegarde", "Applica dopo il backup", "बैकअप के बाद लागू करें", "备份后应用", "Применить после резервного копирования");
            Add(de, en, es, fr, it, hi, zh, ru, "review.action.forceApply", "Erzwungen anwenden", "Force apply", "Aplicar forzadamente", "Appliquer de force", "Applica forzatamente", "जबरन लागू करें", "强制应用", "Применить принудительно");
            Add(de, en, es, fr, it, hi, zh, ru, "review.action.keepNotifyOnly", "Beibehalten (notify-only ohne Erzwingen)", "Keep (notify-only without force)", "Mantener (solo notificación sin forzar)", "Conserver (notification seule sans forçage)", "Mantieni (solo notifica senza forzare)", "रखें (केवल सूचना, बिना Force)", "保留（仅通知，未强制）", "Оставить (только уведомление, без принуждения)");

            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.startupFolderCurrentUser.name", "Startup-Ordner aktueller Benutzer", "Startup folder (current user)");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.startupFolderCurrentUser.description", "Dateien und Verknüpfungen im benutzerspezifischen Startup-Ordner.", "Files and shortcuts in the current user's startup folder.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.startupFolderAllUsers.name", "Startup-Ordner alle Benutzer", "Startup folder (all users)");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.startupFolderAllUsers.description", "Dateien und Verknüpfungen im gemeinsamen Startup-Ordner.", "Files and shortcuts in the shared startup folder.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.registryRun.name", "Registry Run", "Registry Run");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.registryRun.description", "64-Bit bzw. Standard-Run-Keys in HKCU/HKLM.", "64-bit and standard Run keys in HKCU/HKLM.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.registryRunOnce.name", "Registry RunOnce", "Registry RunOnce");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.registryRunOnce.description", "64-Bit bzw. Standard-RunOnce-Keys in HKCU/HKLM.", "64-bit and standard RunOnce keys in HKCU/HKLM.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.wow6432Run.name", "WOW6432 Run", "WOW6432 Run");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.wow6432Run.description", "32-Bit-Run-Keys in HKCU/HKLM.", "32-bit Run keys in HKCU/HKLM.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.wow6432RunOnce.name", "WOW6432 RunOnce", "WOW6432 RunOnce");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.wow6432RunOnce.description", "32-Bit-RunOnce-Keys in HKCU/HKLM.", "32-bit RunOnce keys in HKCU/HKLM.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.policiesExplorerRun.name", "Policies Explorer Run", "Policies Explorer Run");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.policiesExplorerRun.description", "Run-Policies unter Explorer.", "Explorer Run policy values.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.commandProcessorAutoRun.name", "Command Processor AutoRun", "Command Processor AutoRun");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.commandProcessorAutoRun.description", "AutoRun-Hooks für cmd.exe in Benutzer- und Systemkontexten.", "AutoRun hooks for cmd.exe in user and system contexts.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.runOnceEx.name", "RunOnceEx", "RunOnceEx");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.runOnceEx.description", "Verschachtelte RunOnceEx-Unterzweige inklusive zusätzlicher Benutzerhives.", "Nested RunOnceEx subtrees including additional user hives.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.terminalServerInstallRun.name", "Terminal Server Install Run", "Terminal Server Install Run");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.terminalServerInstallRun.description", "Install-Mode-Run-Werte für Terminal-Server-/RDS-Kontexte.", "Install-mode Run values for Terminal Server and RDS contexts.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.terminalServerInstallRunOnce.name", "Terminal Server Install RunOnce", "Terminal Server Install RunOnce");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.terminalServerInstallRunOnce.description", "Install-Mode-RunOnce-Werte für Terminal-Server-/RDS-Kontexte.", "Install-mode RunOnce values for Terminal Server and RDS contexts.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.startupApproved.name", "StartupApproved", "StartupApproved");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.startupApproved.description", "Explorer-Statuswerte für Startup-Elemente.", "Explorer status values for startup items.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.scheduledTasks.name", "Geplante Aufgaben", "Scheduled tasks");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.scheduledTasks.description", "Alle geplanten Aufgaben inklusive versteckter Tasks.", "All scheduled tasks, including hidden tasks.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.scheduledTasksLogon.name", "Tasks mit Logon-Trigger", "Tasks with logon trigger");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.scheduledTasksLogon.description", "Geplante Aufgaben, die bei Anmeldung laufen.", "Scheduled tasks that run at logon.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.scheduledTasksBoot.name", "Tasks mit Boot-/Startup-Trigger", "Tasks with boot or startup trigger");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.scheduledTasksBoot.description", "Geplante Aufgaben mit Boot- oder Startup-Trigger.", "Scheduled tasks with boot or startup trigger.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.winlogonShell.name", "Winlogon Shell", "Winlogon Shell");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.winlogonShell.description", "Abweichungen vom erwarteten Shell-Wert.", "Deviations from the expected shell value.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.winlogonUserinit.name", "Winlogon Userinit", "Winlogon Userinit");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.winlogonUserinit.description", "Abweichungen vom erwarteten Userinit-Wert.", "Deviations from the expected userinit value.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.winlogonNotify.name", "Winlogon Notify", "Winlogon Notify");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.winlogonNotify.description", "Winlogon-Notify-Unterzweige.", "Winlogon Notify subkeys.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.appInitDlls.name", "AppInit DLLs", "AppInit DLLs");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.appInitDlls.description", "Globale DLL-Injektion über AppInit_DLLs.", "Global DLL injection via AppInit_DLLs.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.appCertDlls.name", "AppCert DLLs", "AppCert DLLs");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.appCertDlls.description", "Session-Manager AppCertDlls für Prozessstart-Hooks, nur Bericht.", "Session Manager AppCertDlls process-start hooks, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.ifeoDebugger.name", "IFEO Debugger", "IFEO Debugger");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.ifeoDebugger.description", "Debugger-Hijacks unter Image File Execution Options.", "Debugger hijacks under Image File Execution Options.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.silentProcessExit.name", "SilentProcessExit", "SilentProcessExit");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.silentProcessExit.description", "MonitorProcess-Einträge unter SilentProcessExit.", "MonitorProcess entries under SilentProcessExit.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.wmiPermanentEvents.name", "WMI Permanent Events", "WMI permanent events");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.wmiPermanentEvents.description", "Permanente WMI-Event-Subscriptions und Consumer.", "Permanent WMI event subscriptions and consumers.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.activeSetup.name", "Active Setup", "Active Setup");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.activeSetup.description", "StubPath-basierte Einträge für neue Benutzer.", "StubPath-based entries for new users.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.bootExecute.name", "BootExecute", "BootExecute");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.bootExecute.description", "Session-Manager-BootExecute-Einträge.", "Session Manager BootExecute entries.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.previewHandlers.name", "Preview Handlers", "Preview handlers");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.previewHandlers.description", "COM-basierte Vorschau-Handler aus der PreviewHandlers-Registrierung, nur Bericht.", "COM-based preview handlers from the PreviewHandlers registry, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.namespaceExtensions.name", "Namespace Extensions", "Namespace extensions");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.namespaceExtensions.description", "Explorer-NameSpace-Erweiterungen für Desktop, Dieser PC und Systembereiche, nur Bericht.", "Explorer namespace extensions for Desktop, This PC, and system areas, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.explorerVerbHandlers.name", "Explorer Verb Handlers", "Explorer verb handlers");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.explorerVerbHandlers.description", "COM-basierte DelegateExecute-/ExplorerCommandHandler-Werte unter Shell-Verben inklusive CommandStore und ExtendedSubCommandsKey, nur Bericht.", "COM-based DelegateExecute and ExplorerCommandHandler values under shell verbs, including CommandStore and ExtendedSubCommandsKey, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.browserHelperObjects.name", "Browser Helper Objects", "Browser helper objects");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.browserHelperObjects.description", "IE/Explorer-Browser-Helper-Objects als COM-Unterzweige, nur Bericht.", "IE and Explorer browser helper objects as COM subkeys, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.shellExtensionsApproved.name", "Shell Extensions Approved", "Shell Extensions Approved");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.shellExtensionsApproved.description", "Freigegebene Shell-Erweiterungen aus dem Approved-Zweig, nur Bericht.", "Approved shell extensions from the Approved branch, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.explorerBars.name", "Explorer Bars", "Explorer bars");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.explorerBars.description", "COM-basierte Explorer Bars / Band Objects, nur Bericht.", "COM-based Explorer bars and band objects, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.contextMenuHandlers.name", "Context Menu Handlers", "Context menu handlers");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.contextMenuHandlers.description", "Explorer-Kontextmenü-Handler aus Klassenregistrierungen, nur Bericht.", "Explorer context menu handlers from class registrations, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.iconOverlayHandlers.name", "Icon Overlay Handlers", "Icon overlay handlers");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.iconOverlayHandlers.description", "Explorer-ShellIconOverlayIdentifiers als COM-Handler, nur Bericht.", "Explorer ShellIconOverlayIdentifiers as COM handlers, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.copyHookHandlers.name", "Copy Hook Handlers", "Copy hook handlers");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.copyHookHandlers.description", "Explorer-CopyHook-Handler für Kopier- und Verschiebevorgänge, nur Bericht.", "Explorer copy hook handlers for copy and move operations, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.propertySheetHandlers.name", "Property Sheet Handlers", "Property sheet handlers");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.propertySheetHandlers.description", "Explorer-Eigenschaftsblatt-Handler aus Klassenregistrierungen, nur Bericht.", "Explorer property sheet handlers from class registrations, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.dragDropHandlers.name", "DragDrop Handlers", "DragDrop handlers");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.dragDropHandlers.description", "Explorer-DragDrop-Handler aus Klassenregistrierungen, nur Bericht.", "Explorer drag-and-drop handlers from class registrations, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.columnHandlers.name", "Column Handlers", "Column handlers");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.columnHandlers.description", "Explorer-Spalten-Handler aus Klassenregistrierungen, nur Bericht.", "Explorer column handlers from class registrations, report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.shellExecuteHooks.name", "ShellExecuteHooks", "ShellExecuteHooks");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.shellExecuteHooks.description", "Explorer-ShellExecuteHooks.", "Explorer ShellExecuteHooks.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.sharedTaskScheduler.name", "SharedTaskScheduler", "SharedTaskScheduler");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.sharedTaskScheduler.description", "SharedTaskScheduler-CLSID-Hooks.", "SharedTaskScheduler CLSID hooks.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.ssodl.name", "Shell Service Object Delay Load", "Shell Service Object Delay Load");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.ssodl.description", "SSODL-Registrierungen.", "SSODL registrations.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.logonScripts.name", "Logon-Skripte", "Logon scripts");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.logonScripts.description", "Gruppenrichtlinien-Logon-Skripte.", "Group Policy logon scripts.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.gpScripts.name", "Startup-/GP-Skripte", "Startup and GP scripts");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.gpScripts.description", "Gruppenrichtlinien-Startup-Skripte.", "Group Policy startup scripts.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.userinitMprLogonScript.name", "UserInitMprLogonScript", "UserInitMprLogonScript");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.userinitMprLogonScript.description", "Benutzerdefinierte MPR-Logon-Skripte.", "Custom MPR logon scripts.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.appxStartupTasks.name", "AppX/UWP Startup Tasks", "AppX/UWP startup tasks");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.appxStartupTasks.description", "StartupTask-Status für AppX/MSIX-Aufgaben.", "StartupTask state for AppX and MSIX tasks.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.lsaAuthenticationPackages.name", "LSA Authentication Packages", "LSA authentication packages");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.lsaAuthenticationPackages.description", "LSA-Authentifizierungspakete.", "LSA authentication packages.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.lsaSecuritySupportProviders.name", "Security Support Providers", "Security support providers");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.lsaSecuritySupportProviders.description", "LSA Security Packages und OSConfig-Pakete.", "LSA security packages and OSConfig packages.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.lsaNotificationPackages.name", "Notification Packages", "Notification packages");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.lsaNotificationPackages.description", "LSA Notification Packages.", "LSA notification packages.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.printMonitors.name", "Print Monitors", "Print monitors");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.printMonitors.description", "Druckmonitor-Registrierungen.", "Print monitor registrations.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.portMonitors.name", "Port Monitors", "Port monitors");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.portMonitors.description", "Portmonitor-Registrierungen im Print-Branch.", "Port monitor registrations in the print branch.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.networkProviders.name", "Network Providers", "Network providers");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.networkProviders.description", "Netzwerk-Provider-Reihenfolge und ProviderPath.", "Network provider order and ProviderPath.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.winsockProviders.name", "Winsock Provider", "Winsock provider");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.winsockProviders.description", "Winsock-Kataloge und Namespace-Provider.", "Winsock catalogs and namespace providers.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.legacyRunServices.name", "Legacy RunServices", "Legacy RunServices");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.legacyRunServices.description", "Alte RunServices-Schlüssel.", "Legacy RunServices keys.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.legacyRunServicesOnce.name", "Legacy RunServicesOnce", "Legacy RunServicesOnce");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.legacyRunServicesOnce.description", "Alte RunServicesOnce-Schlüssel.", "Legacy RunServicesOnce keys.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.legacyWindowsLoadKeys.name", "Legacy Windows Load Keys", "Legacy Windows Load keys");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "mechanism.legacyWindowsLoadKeys.description", "Historische Windows\\Load- und Run-Werte.", "Legacy Windows\\Load and Run values.");

            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.drivers.name", "Geladene Treiber und Treiberdienste", "Loaded drivers and driver services");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.drivers.description", "Korrelation zwischen Registry, SCM, WMI und geladenen Modulen.", "Correlation between the registry, SCM, WMI, and loaded modules.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.signatures.name", "Signaturprüfung", "Signature verification");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.signatures.description", "WinVerifyTrust-basierte Signaturprüfung für Treiberdateien.", "WinVerifyTrust-based signature verification for driver files.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.peHeaders.name", "PE-Header und Abschnittsanomalien", "PE headers and section anomalies");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.peHeaders.description", "PE-Struktur und auffällige Abschnittsflags.", "PE structure and suspicious section flags.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.minifilters.name", "Minifilter- und Filterkonfiguration", "Minifilter and filter configuration");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.minifilters.description", "Minifilter-Instanzen und Altitudes.", "Minifilter instances and altitudes.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.correlation.name", "Quervergleich mit Tasks und Services", "Cross-check with tasks and services");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.correlation.description", "Verwaiste Task-Dateien und Korrelationen.", "Orphaned task files and correlations.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.bootIndicators.name", "Boot- und Code-Integrity-Indikatoren", "Boot and code integrity indicators");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.bootIndicators.description", "SystemStartOptions und CI-Konfigurationen lesend prüfen.", "Read-only inspection of SystemStartOptions and CI configurations.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.eventLogs.name", "Relevante Event Logs", "Relevant event logs");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.eventLogs.description", "Code Integrity, System und Defender-Ereignisse lesen.", "Read Code Integrity, System, and Defender events.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.wmiConsistency.name", "WMI-Konsistenz", "WMI consistency");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "rootkit.wmiConsistency.description", "Orphan-Bindings und permanente WMI-Objekte plausibilisieren.", "Validate orphan bindings and permanent WMI objects.");

            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Apply", "Anwenden", "Apply");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Backup", "Backup", "Backup");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Restore", "Wiederherstellen", "Restore");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Rootkit", "Rootkit", "Rootkit");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Scan", "Scan", "Scan");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Autorun", "Autostart", "Autorun");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Service", "Dienst", "Service");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Driver", "Treiber", "Driver");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Rootkit", "Rootkit", "Rootkit");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Warning", "Warnung", "Warning");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Keep", "Beibehalten", "Keep");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Disable", "Deaktivieren", "Disable");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Remove", "Entfernen", "Remove");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Quarantine", "Quarantäne", "Quarantine");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "ReviewManually", "Manuell prüfen", "Review manually");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "RestoreDefault", "Standard wiederherstellen", "Restore default");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Automatic", "Automatisch", "Automatic");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Manual", "Manuell", "Manual");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Disabled", "Deaktiviert", "Disabled");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Boot", "Boot", "Boot");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "System", "System", "System");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Unknown", "Unbekannt", "Unknown");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Valid", "Gültig", "Valid");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Unsigned", "Nicht signiert", "Unsigned");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Invalid", "Ungültig", "Invalid");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Revoked", "Widerrufen", "Revoked");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Error", "Fehler", "Error");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "HeuristicTestSigned", "Heuristisch test-signiert", "Heuristic test-signed");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Nur Bericht", "Nur Bericht", "Report only");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Dry-Run", "Dry-Run", "Dry run");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Dry-Run (Force)", "Dry-Run (Force)", "Dry run (force)");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Erzwungen deaktiviert", "Erzwungen deaktiviert", "Force-disabled");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Deaktiviert", "Deaktiviert", "Disabled");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Nicht automatisch geändert", "Nicht automatisch geändert", "Not changed automatically");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Fehlende Registrypfade", "Fehlende Registrypfade", "Missing registry paths");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Erzwungen entfernt", "Erzwungen entfernt", "Force-removed");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Entfernt", "Entfernt", "Removed");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Mehrfachwert fehlt", "Mehrfachwert fehlt", "Multi-string value missing");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Mehrfachwert-Eintrag nicht gefunden", "Mehrfachwert-Eintrag nicht gefunden", "Multi-string entry not found");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Erzwungen in Quarantäne verschoben", "Erzwungen in Quarantäne verschoben", "Force-moved to quarantine");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "In Quarantäne verschoben", "In Quarantäne verschoben", "Moved to quarantine");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Statuswert fehlt", "Statuswert fehlt", "Status value missing");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Bereits deaktiviert", "Bereits deaktiviert", "Already disabled");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Aktiv", "Aktiv", "Active");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Gefunden", "Gefunden", "Detected");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Zur Vorschau ausgewählt", "Zur Vorschau ausgewählt", "Selected for preview");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Beibehalten", "Beibehalten", "Keep");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Datei fehlt", "Datei fehlt", "File missing");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Nicht anwendbar", "Nicht anwendbar", "Not applicable");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Nicht-PE oder Skriptdatei", "Nicht-PE oder Skriptdatei", "Non-PE or script file");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Datei fehlt oder nicht auflösbar", "Datei fehlt oder nicht auflösbar", "File missing or not resolvable");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Microsoft oder Systempfad", "Microsoft oder Systempfad", "Microsoft or system path");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Nicht-Microsoft oder unbekannt", "Nicht-Microsoft oder unbekannt", "Non-Microsoft or unknown");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Hinweis", "Hinweis", "Notice");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Automatische reversible Deaktivierung wird unterstützt.", "Automatische reversible Deaktivierung wird unterstützt.", "Automatic reversible disabling is supported.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Dieser Mechanismus wird nur scan-/report-basiert behandelt.", "Dieser Mechanismus wird nur scan-/report-basiert behandelt.", "This mechanism is handled as scan/report only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Unbekannter Eintrag.", "Unbekannter Eintrag.", "Unknown entry.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Nicht anwendbar.", "Nicht anwendbar.", "Not applicable.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Reversibel anwendbar, kein Erzwingen nötig.", "Reversibel anwendbar, kein Erzwingen nötig.", "Reversible and applicable, no forcing required.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Erzwingen nach Warnung möglich.", "Erzwingen nach Warnung möglich.", "Force is possible after warning.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Dieser Befundtyp bleibt berichtsbasiert.", "Dieser Befundtyp bleibt berichtsbasiert.", "This finding type remains report-only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Treiberdienste bleiben auch bei Erzwingen geschützt.", "Treiberdienste bleiben auch bei Erzwingen geschützt.", "Driver services remain protected even when forcing.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Windows-geschützter Dienst bleibt auch bei Erzwingen gesperrt.", "Windows-geschützter Dienst bleibt auch bei Erzwingen gesperrt.", "Windows-protected service remains blocked even when forcing.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Microsoft-Dienst bleibt auch bei Erzwingen gesperrt.", "Microsoft-Dienst bleibt auch bei Erzwingen gesperrt.", "Microsoft service remains blocked even when forcing.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Dienstdatei liegt im Windows-Pfad und bleibt geschützt.", "Dienstdatei liegt im Windows-Pfad und bleibt geschützt.", "Service binary is under the Windows path and remains protected.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Dieser notify-only Typ wird nicht automatisiert erzwungen.", "Dieser notify-only Typ wird nicht automatisiert erzwungen.", "This notify-only type cannot be forced automatically.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Dieser notify-only Mechanismus bleibt berichtsbasiert.", "Dieser notify-only Mechanismus bleibt berichtsbasiert.", "This notify-only mechanism remains report-only.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Windows-Komponente ist durch die Schutzliste blockiert und kann nicht erzwungen werden.", "Windows-Komponente ist durch die Schutzliste blockiert und kann nicht erzwungen werden.", "Windows component is blocked by the protection list and cannot be forced.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Komponente lässt sich nicht sicher als Drittanbieter-Binärdatei verifizieren.", "Komponente lässt sich nicht sicher als Drittanbieter-Binärdatei verifizieren.", "Component cannot be safely verified as a third-party binary.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Erzwingen nach expliziter Warnung und frischem Backup möglich.", "Erzwingen nach expliziter Warnung und frischem Backup möglich.", "Force is possible after an explicit warning and a fresh backup.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Systemwiederherstellung ist per Registry deaktiviert.", "Systemwiederherstellung ist per Registry deaktiviert.", "System Restore is disabled via the registry.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Häufige Ursachen sind deaktivierter Computerschutz oder das Windows-Frequenzlimit für Wiederherstellungspunkte.", "Häufige Ursachen sind deaktivierter Computerschutz oder das Windows-Frequenzlimit für Wiederherstellungspunkte.", "Common causes are disabled system protection or the Windows restore point frequency limit.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "value.errorPrefix", "Fehler: {0}", "Error: {0}");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "progress.applyItem", "Wende Änderung an: {0}", "Applying change: {0}");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "progress.backupItem", "Sichere {0}", "Backing up {0}");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "progress.backupService", "Sichere Dienst {0}", "Backing up service {0}");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Bereite Sicherung vor", "Bereite Sicherung vor", "Preparing backup");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Erstelle Wiederherstellungspunkt", "Erstelle Wiederherstellungspunkt", "Creating restore point");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Schreibe Sicherungsmanifest", "Schreibe Sicherungsmanifest", "Writing backup manifest");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Sicherung abgeschlossen", "Sicherung abgeschlossen", "Backup completed");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "progress.restoreItem", "Wiederherstellung: {0}", "Restoring: {0}");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "progress.disableService", "Deaktiviere Dienst {0}", "Disabling service {0}");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "value.restorePointCreatedSequence", "Systemwiederherstellungspunkt erstellt. Sequenz: {0}.", "Restore point created. Sequence: {0}.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "value.restorePointAvailableSequence", "Systemwiederherstellungspunkt verfügbar. Sequenz: {0}. Windows hat wegen Frequenzlimit keinen neuen Punkt angelegt.", "Restore point available. Sequence: {0}. Windows did not create a new restore point because of the frequency limit.");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "value.restorePointNotCreatedCode", "Systemwiederherstellungspunkt nicht erstellt. Rückgabecode: {0}", "Restore point was not created. Return code: {0}");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "value.restorePointUnavailable", "Systemwiederherstellungspunkt nicht verfügbar: {0}", "Restore point unavailable: {0}");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "value.restorePointNotVerified", "Systemwiederherstellungspunkt von Windows angenommen, aber nicht nachweisbar. {0}", "Restore point was accepted by Windows but could not be verified. {0}");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "value.restorePointFrequency", "Windows-Frequenzlimit für Wiederherstellungspunkte: {0} Minute(n).", "Windows restore point frequency limit: {0} minute(s).");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Analysiere Treiberinventar", "Analysiere Treiberinventar", "Analyzing driver inventory");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Prüfe Boot- und Code-Integrity-Indikatoren", "Prüfe Boot- und Code-Integrity-Indikatoren", "Checking boot and code integrity indicators");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Lese relevante Event Logs", "Lese relevante Event Logs", "Reading relevant event logs");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Prüfe WMI-Konsistenz", "Prüfe WMI-Konsistenz", "Checking WMI consistency");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Prüfe Aufgabenkonsistenz", "Prüfe Aufgabenkonsistenz", "Checking task consistency");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Treiber-/Integritätsprüfung", "Treiber-/Integritätsprüfung", "Driver and integrity inspection");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Treiberdienst", "Treiberdienst", "Driver service");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Dienst (Delayed Auto Start)", "Dienst (Delayed Auto Start)", "Service (delayed auto start)");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Dienst (Auto Start)", "Dienst (Auto Start)", "Service (auto start)");
            AddEnglishFallback(de, en, es, fr, it, hi, zh, ru, "Heuristik", "Heuristik", "Heuristic");

            return new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
            {
                { "de", de },
                { "en", en },
                { "es", es },
                { "fr", fr },
                { "it", it },
                { "hi", hi },
                { "zh", zh },
                { "ru", ru }
            };
        }

        private static void Add(
            IDictionary<string, string> de,
            IDictionary<string, string> en,
            IDictionary<string, string> es,
            IDictionary<string, string> fr,
            IDictionary<string, string> it,
            IDictionary<string, string> hi,
            IDictionary<string, string> zh,
            IDictionary<string, string> ru,
            string key,
            string deValue,
            string enValue,
            string esValue,
            string frValue,
            string itValue,
            string hiValue,
            string zhValue,
            string ruValue)
        {
            de[key] = deValue;
            en[key] = enValue;
            es[key] = esValue;
            fr[key] = frValue;
            it[key] = itValue;
            hi[key] = hiValue;
            zh[key] = zhValue;
            ru[key] = ruValue;
        }

        private static void AddEnglishFallback(
            IDictionary<string, string> de,
            IDictionary<string, string> en,
            IDictionary<string, string> es,
            IDictionary<string, string> fr,
            IDictionary<string, string> it,
            IDictionary<string, string> hi,
            IDictionary<string, string> zh,
            IDictionary<string, string> ru,
            string key,
            string deValue,
            string englishValue)
        {
            Add(de, en, es, fr, it, hi, zh, ru, key, deValue, englishValue, englishValue, englishValue, englishValue, englishValue, englishValue, englishValue);
        }
    }
}