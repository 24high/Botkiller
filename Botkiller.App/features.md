# Botkiller Featureübersicht

## Überblick

Botkiller ist ein defensives Analyse- und Bereinigungstool für autorisierte Windows-11-Systeme. Der Schwerpunkt liegt auf dem Erkennen von Autostart- und Persistenzmechanismen, auffälligen Diensten sowie Treiber- und Rootkit-Indikatoren. Der Standardablauf ist vorsichtig aufgebaut: Scan, Vorschau, Backup, explizite Bestätigung und erst danach eine reversible Änderung.

## Hauptfunktionen

- Umfassender Autostart- und Persistenzscan über klassische und moderne Windows-Mechanismen.
- Dienstescan für automatisch startende und verzögert startende Dienste mit Schutzlisten für kritische Windows-Komponenten.
- Abgestufte Dienstrichtlinien mit den Stufen `Off`, `Low`, `Medium` und `High`.
- Rootkit- und Treiberprüfung mit Fokus auf geladene Treiber, Signaturen, PE-Anomalien, Minifilter, Boot-Indikatoren, Ereignisprotokolle und WMI-Konsistenz.
- Dry-Run-Modus für reine Vorschau ohne schreibende Änderungen.
- Änderungsprüfung vor der Bereinigung mit separater Darstellung regulärer und scan-only Einträge.
- Backup- und Restore-Funktion mit Backup-Manifest sowie verifizierter Prüfung des Wiederherstellungspunkts.
- Reversible Bereinigung für sichere Mechanismen wie Registry-, Startup-, Task- und Dienständerungen.
- Fehleraggregation während der Bereinigung mit abschließender Fehlerübersicht statt vieler Einzelmeldungen.
- Export eines JSON-Berichts über alle Befunde.
- Live-Protokollansicht für Scan-, Backup-, Restore- und Bereinigungsschritte.
- Mehrsprachige Oberfläche mit Deutsch, Englisch, Spanisch, Französisch, Italienisch, Hindi, Chinesisch und Russisch.

## Gescannte Autostart-Mechanismen

### Benutzer- und System-Startup

- Startup-Ordner aktueller Benutzer
- Startup-Ordner aller Benutzer
- StartupApproved-Statuswerte für Startup-Einträge
- AppX/UWP Startup Tasks für paketierte Apps

### Klassische Registry-Run-Pfade

- Registry Run
- Registry RunOnce
- WOW6432 Run
- WOW6432 RunOnce
- Policies Explorer Run
- Command Processor AutoRun
- RunOnceEx
- Terminal Server Install Run
- Terminal Server Install RunOnce
- Legacy RunServices
- Legacy RunServicesOnce
- Legacy Windows Load Keys

### Aufgaben und Skripte

- Geplante Aufgaben allgemein, inklusive versteckter Tasks
- Geplante Aufgaben mit Logon-Trigger
- Geplante Aufgaben mit Boot- oder Startup-Trigger
- Logon-Skripte
- Startup- und Gruppenrichtlinien-Skripte
- UserInitMprLogonScript

### Winlogon-, Session- und Prozess-Hooks

- Winlogon Shell
- Winlogon Userinit
- Winlogon Notify
- AppInit DLLs
- AppCert DLLs
- IFEO Debugger
- SilentProcessExit
- Permanente WMI-Event-Subscriptions und Consumer
- Active Setup
- BootExecute

### Explorer-, Shell- und COM-basierte Persistenz

- Preview Handlers
- Namespace Extensions
- Explorer Verb Handlers
- Browser Helper Objects
- Shell Extensions Approved
- Explorer Bars
- Context Menu Handlers
- Icon Overlay Handlers
- Copy Hook Handlers
- Property Sheet Handlers
- DragDrop Handlers
- Column Handlers
- ShellExecuteHooks
- SharedTaskScheduler
- Shell Service Object Delay Load

### Sicherheits-, Netzwerk- und systemnahe Erweiterungspunkte

- LSA Authentication Packages
- LSA Security Support Providers
- LSA Notification Packages
- Print Monitors
- Port Monitors
- Network Providers
- Winsock Providers

## Rootkit- und Treiberprüfungen

- Geladene Treiber und Treiberdienste
- Signaturprüfung für Treiberdateien
- PE-Header- und Abschnittsanomalien
- Minifilter- und Filterkonfiguration
- Quervergleich mit Tasks und Services
- Boot- und Code-Integrity-Indikatoren
- Relevante Event Logs
- WMI-Konsistenz

## Backup- und Änderungsmodell

- Vor Änderungen wird ein Backup-Manifest erzeugt.
- Registry-Werte, Registry-Schlüssel, Startup-Dateien, geplante Aufgaben und Dienstkonfigurationen können gesichert werden.
- Vor dem Anwenden von Änderungen wird versucht, einen Wiederherstellungspunkt anzulegen und zu verifizieren.
- Änderungen können im Restore-Modus anhand des Backup-Manifests wiederhergestellt werden.

## Sicherheits- und Bedienkonzept

- Kritische Windows-Dienste und sensible Systemkomponenten sind durch Schutzlisten abgesichert.
- Nicht jeder gefundene Mechanismus wird automatisch entfernt.
- Besonders heikle Bereiche wie Winlogon, WMI, BootExecute, LSA-Pakete und viele Shell-Erweiterungen werden bewusst nur berichtsbasiert oder nur nach expliziter Bestätigung behandelt.
- Scan-only und regulär anwendbare Einträge werden im Bestätigungsdialog getrennt dargestellt.
- Erzwungene Änderungen an besonders sensiblen Einträgen erfordern zusätzliche Warnungen und Bestätigungen.

## Typischer Ablauf

1. Mechanismen und Prüfbereiche auswählen.
2. Scan starten.
3. Befunde in der Ergebnisliste prüfen.
4. Änderungsplan im Review-Dialog kontrollieren.
5. Backup und optionalen Wiederherstellungspunkt erstellen.
6. Änderungen anwenden oder im Dry-Run nur simulieren.
7. Bei Bedarf über das Backup-Manifest wiederherstellen.