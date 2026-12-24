; *** Inno Setup version 6.1.0+ Romanian messages ***
; Translator : Alexandru Bogdan Munteanu (muntealb@gmail.com)
;
; To download user-contributed translations of this file, go to:
;   https://jrsoftware.org/files/istrans/
;
; Note: When translating this text, do not add periods (.) to the end of
; messages that didn't have them already, because on those messages Inno
; Setup adds the periods automatically (appending a period would result in
; two periods being displayed).

[LangOptions]
; The following three entries are very important. Be sure to read and 
; understand the '[LangOptions] section' topic in the help file.
LanguageName=Rom<00E2>n<0103>
LanguageID=$0418
LanguageCodePage=1250
; If the language you are translating to requires special font faces or
; sizes, uncomment any of the following entries and change them accordingly.
;DialogFontName=
;DialogFontSize=8
;WelcomeFontName=Verdana
;WelcomeFontSize=12
;TitleFontName=Arial
;TitleFontSize=29
;CopyrightFontName=Arial
;CopyrightFontSize=8

[Messages]

; *** Application titles
SetupAppTitle=Instalare
SetupWindowTitle=Instalare - %1
UninstallAppTitle=Dezinstalare
UninstallAppFullTitle=Dezinstalare %1

; *** Misc. common
InformationTitle=InformaĹŁii
ConfirmTitle=Confirmare
ErrorTitle=Eroare

; *** SetupLdr messages
SetupLdrStartupMessage=Va fi instalat programul %1. Vrei sÄ continui?
LdrCannotCreateTemp=Nu pot crea o filÄ temporarÄ. Instalare abandonatÄ
LdrCannotExecTemp=Nu pot executa o filÄ din dosarul temporar. Instalare abandonatÄ
HelpTextNote=

; *** Startup error messages
LastErrorMessage=%1.%n%nEroarea %2: %3
SetupFileMissing=Fila %1 lipseĹźte din dosarul de instalare. CorecteazÄ problema sau foloseĹźte o altÄ copie a programului.
SetupFileCorrupt=Filele de instalare sĂ®nt stricate (corupte). FoloseĹźte o altÄ copie a programului.
SetupFileCorruptOrWrongVer=Filele de instalare sĂ®nt stricate (corupte) sau sĂ®nt incompatibile cu aceastÄ versiune a Instalatorului. RemediazÄ problema sau foloseĹźte o altÄ copie a programului.
InvalidParameter=Un parametru invalid a fost trecut cÄtre linia de comandÄ:%n%n%1
SetupAlreadyRunning=Instalarea ruleazÄ deja.
WindowsVersionNotSupported=Acest program nu suportÄ versiunea de Windows care ruleazÄ pe calculatorul tÄu.
WindowsServicePackRequired=Acest program necesitÄ %1 Service Pack %2 sau mai nou.
NotOnThisPlatform=Acest program nu va rula pe %1.
OnlyOnThisPlatform=Acest program trebuie sÄ ruleze pe %1.
OnlyOnTheseArchitectures=Acest program poate fi instalat doar pe versiuni de Windows proiectate pentru urmÄtoarele arhitecturi de procesor:%n%n%1
WinVersionTooLowError=Acest program necesitÄ %1 versiunea %2 sau mai nouÄ.
WinVersionTooHighError=Acest program nu poate fi instalat pe %1 versiunea %2 sau mai nouÄ.
AdminPrivilegesRequired=Trebuie sÄ fii logat ca Administrator pentru instalarea acestui program.
PowerUserPrivilegesRequired=Trebuie sÄ fii logat ca Administrator sau ca Membru al Grupului de Utilizatori PricepuĹŁi ("Power Users") pentru a instala acest program.
SetupAppRunningError=Instalatorul a detectat cÄ %1 ruleazÄ Ă®n acest moment.%n%nĂŽnchide toate instanĹŁele programului respectiv, apoi clicheazÄ OK pentru a continua sau AnuleazÄ pentru a abandona instalarea.
UninstallAppRunningError=Dezinstalatorul a detectat cÄ %1 ruleazÄ Ă®n acest moment.%n%nĂŽnchide toate instanĹŁele programului respectiv, apoi clicheazÄ OK pentru a continua sau AnuleazÄ pentru a abandona dezinstalarea.

; *** Startup questions
PrivilegesRequiredOverrideTitle=Select Modul de Instalare al Instalatorului
PrivilegesRequiredOverrideInstruction=SelecteazÄ modul de instalare
PrivilegesRequiredOverrideText1=%1 poate fi instalat pentru toĹŁi utilizatorii (necesitÄ calitatea de administrator), sau doar pentru tine.
PrivilegesRequiredOverrideText2=%1 poate fi instalat doar pentru tine, sau pentru toĹŁi utilizatorii (necesitÄ calitatea de administrator).
PrivilegesRequiredOverrideAllUsers=InstaleazÄ pentru toĹŁi utiliz&atorii
PrivilegesRequiredOverrideAllUsersRecommended=InstaleazÄ pentru toĹŁi utiliz&atorii (recomandat)
PrivilegesRequiredOverrideCurrentUser=InstaleazÄ doar pentru &mine
PrivilegesRequiredOverrideCurrentUserRecommended=InstaleazÄ doar pentru &mine (recomandat)

; *** Misc. errors
ErrorCreatingDir=Instalatorul nu a putut crea dosarul "%1"
ErrorTooManyFilesInDir=Nu pot crea o filÄ Ă®n dosarul "%1" din cauzÄ cÄ are deja prea multe file

; *** Setup common messages
ExitSetupTitle=Abandonarea InstalÄrii
ExitSetupMessage=Instalarea nu este terminatÄ. DacÄ o abandonezi acum, programul nu va fi instalat.%n%nPoĹŁi sÄ rulezi Instalatorul din nou altÄ datÄ pentru a termina instalarea.%n%nAbandonezi Instalarea?
AboutSetupMenuItem=&Despre Instalator...
AboutSetupTitle=Despre Instalator
AboutSetupMessage=%1 versiunea %2%n%3%n%n%1 sit:%n%4
AboutSetupNote=
TranslatorNote=

; *** Buttons
ButtonBack=< ĂŽna&poi
ButtonNext=&ContinuÄ >
ButtonInstall=&InstaleazÄ
ButtonOK=OK
ButtonCancel=AnuleazÄ
ButtonYes=&Da
ButtonYesToAll=Da la &Tot
ButtonNo=&Nu
ButtonNoToAll=N&u la Tot
ButtonFinish=&FinalizeazÄ
ButtonBrowse=&ExploreazÄ...
ButtonWizardBrowse=Explo&reazÄ...
ButtonNewFolder=Creea&zÄ Dosar Nou

; *** "Select Language" dialog messages
SelectLanguageTitle=Selectarea Limbii Instalatorului
SelectLanguageLabel=SelecteazÄ limba folositÄ pentru instalare:

; *** Common wizard text
ClickNext=ClicheazÄ pe ContinuÄ pentru a avansa cu instalarea sau pe AnuleazÄ pentru a o abandona.
BeveledLabel=
BrowseDialogTitle=Explorare dupÄ Dosar
BrowseDialogLabel=SelecteazÄ un dosar din lista de mai jos, apoi clicheazÄ pe OK.
NewFolderName=Dosar Nou

; *** "Welcome" wizard page
WelcomeLabel1=Bun venit la Instalarea [name]
WelcomeLabel2=Programul [name/ver] va fi instalat pe calculator.%n%nEste recomandat sÄ Ă®nchizi toate celelalte aplicaĹŁii Ă®nainte de a continua.

; *** "Password" wizard page
WizardPassword=ParolÄ
PasswordLabel1=AceastÄ instalare este protejatÄ prin parolÄ.
PasswordLabel3=CompleteazÄ parola, apoi clicheazÄ pe ContinuÄ pentru a merge mai departe. Tipul literelor din parolÄ (Majuscule/minuscule) este luat Ă®n considerare.
PasswordEditLabel=&ParolÄ:
IncorrectPassword=Parola pe care ai introdus-o nu este corectÄ. ReĂ®ncearcÄ.

; *** "License Agreement" wizard page
WizardLicense=Acord de LicenĹŁiere
LicenseLabel=CiteĹźte informaĹŁiile urmÄtoare Ă®nainte de a continua, sĂ®nt importante.
LicenseLabel3=CiteĹźte urmÄtorul Acord de LicenĹŁiere. Trebuie sÄ accepĹŁi termenii acestui acord Ă®nainte de a continua instalarea.
LicenseAccepted=&Accept licenĹŁa
LicenseNotAccepted=&Nu accept licenĹŁa

; *** "Information" wizard pages
WizardInfoBefore=InformaĹŁii
InfoBeforeLabel=CiteĹźte informaĹŁiile urmÄtoare Ă®nainte de a continua, sĂ®nt importante.
InfoBeforeClickLabel=CĂ®nd eĹźti gata de a trece la Instalare, clicheazÄ pe ContinuÄ.
WizardInfoAfter=InformaĹŁii
InfoAfterLabel=CiteĹźte informaĹŁiile urmÄtoare Ă®nainte de a continua, sĂ®nt importante.
InfoAfterClickLabel=CĂ®nd eĹźti gata de a trece la Instalare, clicheazÄ pe ContinuÄ.

; *** "User Information" wizard page
WizardUserInfo=InformaĹŁii despre Utilizator
UserInfoDesc=CompleteazÄ informaĹŁiile cerute.
UserInfoName=&Utilizator:
UserInfoOrg=&OrganizaĹŁie:
UserInfoSerial=NumÄr de &Serie:
UserInfoNameRequired=Trebuie sÄ introduci un nume.

; *** "Select Destination Location" wizard page
WizardSelectDir=Selectarea Locului de DestinaĹŁie
SelectDirDesc=Unde vrei sÄ instalezi [name]?
SelectDirLabel3=Instalatorul va pune [name] Ă®n dosarul specificat mai jos.
SelectDirBrowseLabel=Pentru a avansa cu instalarea, clicheazÄ pe ContinuÄ. DacÄ vrei sÄ selectezi un alt dosar, clicheazÄ pe ExploreazÄ.
DiskSpaceGBLabel=Este necesar un spaĹŁiu liber de stocare de cel puĹŁin [gb] GB.
DiskSpaceMBLabel=Este necesar un spaĹŁiu liber de stocare de cel puĹŁin [mb] MB.
CannotInstallToNetworkDrive=Instalatorul nu poate realiza instalarea pe un dispozitiv de reĹŁea.
CannotInstallToUNCPath=Instalatorul nu poate realiza instalarea pe o cale Ă®n format UNC.
InvalidPath=Trebuie sÄ introduci o cale completÄ, inclusiv litera dispozitivului; de exemplu:%n%nC:\APP%n%nsau o cale UNC de forma:%n%n\\server\share
InvalidDrive=Dispozitivul sau partajul UNC pe care l-ai selectat nu existÄ sau nu este accesibil. SelecteazÄ altul.
DiskSpaceWarningTitle=SpaĹŁiu de Stocare Insuficient
DiskSpaceWarning=Instalarea necesitÄ cel puĹŁin %1 KB de spaĹŁiu de stocare liber, dar dispozitivul selectat are doar %2 KB liberi.%n%nVrei sÄ continui oricum?
DirNameTooLong=Numele dosarului sau al cÄii este prea lung.
InvalidDirName=Numele dosarului nu este valid.
BadDirName32=Numele dosarelor nu pot include unul din urmÄtoarele caractere:%n%n%1
DirExistsTitle=Dosarul ExistÄ
DirExists=Dosarul:%n%n%1%n%nexistÄ deja. Vrei totuĹźi sÄ instalezi Ă®n acel dosar?
DirDoesntExistTitle=Dosarul Nu ExistÄ
DirDoesntExist=Dosarul:%n%n%1%n%nnu existÄ. Vrei ca el sÄ fie creat?

; *** "Select Components" wizard page
WizardSelectComponents=Selectarea Componentelor
SelectComponentsDesc=Care dintre componente trebuie instalate?
SelectComponentsLabel2=SelecteazÄ componentele de instalat; deselecteazÄ componentele care nu trebuie instalate. ClicheazÄ pe ContinuÄ pentru a merge mai departe.
FullInstallation=Instalare CompletÄ
; if possible don't translate 'Compact' as 'Minimal' (I mean 'Minimal' in your language)
CompactInstallation=Instalare CompactÄ
CustomInstallation=Instalare PersonalizatÄ
NoUninstallWarningTitle=Componentele ExistÄ
NoUninstallWarning=Instalatorul a detectat cÄ urmÄtoarele componente sĂ®nt deja instalate pe calculator:%n%n%1%n%nDeselectarea lor nu le va dezinstala.%n%nVrei sÄ continui oricum?
ComponentSize1=%1 KB
ComponentSize2=%1 MB
ComponentsDiskSpaceGBLabel=SelecĹŁia curentÄ necesitÄ cel puĹŁin [gb] GB spaĹŁiu de stocare.
ComponentsDiskSpaceMBLabel=SelecĹŁia curentÄ necesitÄ cel puĹŁin [mb] MB spaĹŁiu de stocare.

; *** "Select Additional Tasks" wizard page
WizardSelectTasks=Selectarea Sarcinilor Suplimentare
SelectTasksDesc=Ce sarcini suplimentare trebuie Ă®ndeplinite?
SelectTasksLabel2=SelecteazÄ sarcinile suplimentare care trebuie Ă®ndeplinite Ă®n timpul instalÄrii [name], apoi clicheazÄ pe ContinuÄ.

; *** "Select Start Menu Folder" wizard page
WizardSelectProgramGroup=Selectarea Dosarului din Meniul de Start
SelectStartMenuFolderDesc=Unde trebuie sÄ fie plasate scurtÄturile programului?
SelectStartMenuFolderLabel3=ScurtÄturile vor fi plasate Ă®n dosarul specificat mai jos al Meniului de Start.
SelectStartMenuFolderBrowseLabel=Pentru a avansa cu instalarea, clicheazÄ pe ContinuÄ. DacÄ vrei sÄ selectezi un alt dosar, clicheazÄ pe ExploreazÄ.
MustEnterGroupName=Trebuie sÄ introduci numele dosarului.
GroupNameTooLong=Numele dosarului sau al cÄii este prea lung.
InvalidGroupName=Numele dosarului nu este valid.
BadGroupName=Numele dosarului nu poate include unul dintre caracterele urmÄtoarele:%n%n%1
NoProgramGroupCheck2=Nu crea un &dosar Ă®n Meniul de Start

; *** "Ready to Install" wizard page
WizardReady=PregÄtit de Instalare
ReadyLabel1=Instalatorul e pregÄtit pentru instalarea [name] pe calculator.
ReadyLabel2a=ClicheazÄ pe InstaleazÄ pentru a continua cu instalarea, sau clicheazÄ pe ĂŽnapoi dacÄ vrei sÄ revezi sau sÄ schimbi setÄrile.
ReadyLabel2b=ClicheazÄ pe InstaleazÄ pentru a continua cu instalarea.
ReadyMemoUserInfo=Info Utilizator:
ReadyMemoDir=Loc de DestinaĹŁie:
ReadyMemoType=Tip de Instalare:
ReadyMemoComponents=Componente Selectate:
ReadyMemoGroup=Dosarul Meniului de Start:
ReadyMemoTasks=Sarcini Suplimentare:

; *** TDownloadWizardPage wizard page and DownloadTemporaryFile
DownloadingLabel=Descarc file suplimentare...
ButtonStopDownload=O&preĹźte descÄrcarea
StopDownload=Sigur vrei sÄ opreĹźti descÄrcarea?
ErrorDownloadAborted=DescÄrcare abandonatÄ
ErrorDownloadFailed=DescÄrcare eĹźuatÄ: %1 %2
ErrorDownloadSizeFailed=ObĹŁinerea mÄrimii a eĹźuat: %1 %2
ErrorFileHash1=HaĹźul filei a eĹźuat: %1
ErrorFileHash2=HaĹźul filei e nevalid: aĹźteptat %1, gÄsit %2
ErrorProgress=Progres nevalid: %1 of %2
ErrorFileSize=MÄrime a filei nevalidÄ: aĹźteptatÄ %1, gÄsitÄ %2

; *** "Preparing to Install" wizard page
WizardPreparing=PregÄtire pentru Instalare
PreparingDesc=Instalatorul pregÄteĹźte instalarea [name] pe calculator.
PreviousInstallNotCompleted=Instalarea/dezinstalarea anterioarÄ a unui program nu a fost terminatÄ. Va trebui sÄ reporneĹźti calculatorul pentru a termina operaĹŁia precedentÄ.%n%nDupÄ repornirea calculatorului, ruleazÄ Instalatorul din nou pentru a realiza instalarea [name].
CannotContinue=Instalarea nu poate continua. ClicheazÄ pe AnuleazÄ pentru a o Ă®nchide.
ApplicationsFound=AplicaĹŁiile urmÄtoare folosesc file care trebuie actualizate de cÄtre Instalator. Este recomandat sÄ permiĹŁi Instalatorului sÄ Ă®nchidÄ automat aplicaĹŁiile respective.
ApplicationsFound2=AplicaĹŁiile urmÄtoare folosesc file care trebuie actualizate de cÄtre Instalator. Este recomandat sÄ permiĹŁi Instalatorului sÄ Ă®nchidÄ automat aplicaĹŁiile respective. DupÄ ce instalarea e terminatÄ, Instalatorul va Ă®ncerca sÄ reporneascÄ aplicaĹŁiile.
CloseApplications=ĂŽnchide &automat aplicaĹŁiile
DontCloseApplications=Nu Ă®nchi&de aplicaĹŁiile
ErrorCloseApplications=Instalatorul nu a putut Ă®nchide automat toate aplicaĹŁiile. ĂŽnainte de a continua, e recomandat sÄ Ă®nchizi manual toate aplicaĹŁiile care folosesc file ce trebuie actualizate de Instalator.
PrepareToInstallNeedsRestart=Instalatorul trebuie sÄ repornescÄ calculatorul. DupÄ repornire, ruleazÄ Instalatorul din nou pentru a termina instalarea [name].%n%nVrei sÄ reporneĹźti acum?

; *** "Installing" wizard page
WizardInstalling=Instalare Ă®n DesfÄĹźurare
InstallingLabel=AĹźteaptÄ sÄ se termine instalarea [name] pe calculator.

; *** "Setup Completed" wizard page
FinishedHeadingLabel=Finalizarea InstalÄrii [name]
FinishedLabelNoIcons=Instalarea [name] pe calculator a fost terminatÄ.
FinishedLabel=Instalarea [name] pe calculator a fost terminatÄ. AplicaĹŁia poate fi lansatÄ prin clicarea pe icoanele instalate.
ClickFinish=ClicheazÄ pe FinalizeazÄ pentru a pÄrÄsi Instalatorul.
FinishedRestartLabel=Pentru a termina instalarea [name], trebuie repornit calculatorul. Vrei sÄ fie repornit acum?
FinishedRestartMessage=Pentru a termina instalarea [name], trebuie repornit calculatorul.%n%nVrei sÄ fie repornit acum?
ShowReadmeCheck=Da, vreau sÄ vÄd fila de informare (README)
YesRadio=&Da, reporneĹźte calculatorul acum
NoRadio=&Nu, voi reporni eu calculatorul mai tĂ®rziu
; used for example as 'Run MyProg.exe'
RunEntryExec=RuleazÄ %1
; used for example as 'View Readme.txt'
RunEntryShellExec=Vezi %1

; *** "Setup Needs the Next Disk" stuff
ChangeDiskTitle=Instalatorul NecesitÄ Discul UrmÄtor
SelectDiskLabel2=Introdu Discul %1 Ĺźi clicheazÄ pe OK.%n%nDacÄ filele de pe acest disc pot fi gÄsite Ă®ntr-un alt dosar decĂ®t cel afiĹźat mai jos, introdu calea corectÄ sau clicheazÄ pe ExploreazÄ.
PathLabel=&Cale:
FileNotInDir2=Fila "%1" nu poate fi gÄsitÄ Ă®n "%2". Introdu discul corect sau selecteazÄ alt dosar.
SelectDirectoryLabel=SpecificÄ locul discului urmÄtor.

; *** Installation phase messages
SetupAborted=Instalarea nu a fost terminatÄ.%n%nCorecteazÄ problema Ĺźi apoi ruleazÄ Instalarea din nou.
AbortRetryIgnoreSelectAction=SelecteazÄ acĹŁiunea
AbortRetryIgnoreRetry=ĂŽncearcÄ din &nou
AbortRetryIgnoreIgnore=&IgnorÄ eroarea Ĺźi continuÄ
AbortRetryIgnoreCancel=AnuleazÄ instalarea

; *** Installation status messages
StatusClosingApplications=ĂŽnchid aplicaĹŁiile...
StatusCreateDirs=Creez dosarele...
StatusExtractFiles=Extrag filele...
StatusCreateIcons=Creez scurtÄturile...
StatusCreateIniEntries=Creez intrÄrile INI...
StatusCreateRegistryEntries=Creez intrÄrile Ă®n registru...
StatusRegisterFiles=ĂŽnregistrez filele...
StatusSavingUninstall=Salvez informaĹŁiile de dezinstalare...
StatusRunProgram=Finalizez instalarea...
StatusRestartingApplications=Repornesc aplicaĹŁiile...
StatusRollback=ReĂ®ntorc la starea iniĹŁialÄ, prin anularea modificÄrilor fÄcute...

; *** Misc. errors
ErrorInternal2=Eroare InternÄ: %1
ErrorFunctionFailedNoCode=%1 a eĹźuat
ErrorFunctionFailed=%1 a eĹźuat; cod %2
ErrorFunctionFailedWithMessage=%1 a eĹźuat; cod %2.%n%3
ErrorExecutingProgram=Nu pot executa fila:%n%1

; *** Registry errors
ErrorRegOpenKey=Eroare la deschiderea cheii de registru:%n%1\%2
ErrorRegCreateKey=Eroare la crearea cheii de registru:%n%1\%2
ErrorRegWriteKey=Eroare la scrierea Ă®n cheia de registru:%n%1\%2

; *** INI errors
ErrorIniEntry=Eroare la crearea intrÄrii INI Ă®n fiĹźierul "%1".

; *** File copying errors
FileAbortRetryIgnoreSkipNotRecommended=&Sari peste aceastÄ filÄ (nerecomandat)
FileAbortRetryIgnoreIgnoreNotRecommended=&IgnorÄ eroarea Ĺźi continuÄ (nerecomandat)
SourceIsCorrupted=Fila sursÄ este stricatÄ (coruptÄ)
SourceDoesntExist=Fila sursÄ "%1" nu existÄ
ExistingFileReadOnly2=Fila deja existentÄ nu poate fi Ă®nlocuitÄ pentru cÄ-i marcatÄ doar-citire.
ExistingFileReadOnlyRetry=ĂŽnlÄtu&rÄ atributul doar-citire Ĺźi reĂ®ncearcÄ
ExistingFileReadOnlyKeepExisting=&PÄstreazÄ fila existentÄ
ErrorReadingExistingDest=A apÄrut o eroare la citirea filei deja existente:
FileExistsSelectAction=SelecteazÄ acĹŁiunea
FileExists2=Fila existÄ deja.
FileExistsOverwriteExisting=&Suprascrie fila existentÄ
FileExistsKeepExisting=&PÄstreazÄ fila existentÄ
FileExistsOverwriteOrKeepAll=&FÄ la fel pentru conflictele urmÄtoare
ExistingFileNewerSelectAction=SelecteazÄ acĹŁiunea
ExistingFileNewer2=Fila existentÄ e mai nouÄ decĂ®t cea pe care Ă®ncearcÄ Instalatorul s-o instaleze.
ExistingFileNewerOverwriteExisting=&Suprascrie fila existentÄ
ExistingFileNewerKeepExisting=&PÄstreazÄ fila existentÄ (recomandat)
ExistingFileNewerOverwriteOrKeepAll=&FÄ la fel pentru conflictele urmÄtoare
ErrorChangingAttr=A apÄrut o eroare Ă®n timpul schimbÄrii atributelor filei deja existente:
ErrorCreatingTemp=A apÄrut o eroare Ă®n timpul creÄrii filei Ă®n dosarul de destinaĹŁie:
ErrorReadingSource=A apÄrut o eroare Ă®n timpul citirii filei sursÄ:
ErrorCopying=A apÄrut o eroare Ă®n timpul copierii filei:
ErrorReplacingExistingFile=A apÄrut o eroare Ă®n timpul Ă®nlocuirii filei deja existente:
ErrorRestartReplace=Repornirea/ĂŽnlocuirea a eĹźuat:
ErrorRenamingTemp=A apÄrut o eroare Ă®n timpul renumirii unei file din dosarul de destinaĹŁie:
ErrorRegisterServer=Nu pot Ă®nregistra DLL/OCX: %1
ErrorRegSvr32Failed=RegSvr32 a eĹźuat, avĂ®nd codul de ieĹźire %1
ErrorRegisterTypeLib=Nu pot Ă®nregistra biblioteca de tipuri: %1

; *** Uninstall display name markings
; used for example as 'My Program (32-bit)'
UninstallDisplayNameMark=%1 (%2)
; used for example as 'My Program (32-bit, All users)'
UninstallDisplayNameMarks=%1 (%2, %3)
UninstallDisplayNameMark32Bit=32-biĹŁi
UninstallDisplayNameMark64Bit=64-biĹŁi
UninstallDisplayNameMarkAllUsers=ToĹŁi utilizatorii
UninstallDisplayNameMarkCurrentUser=Utilizatorul curent

; *** Post-installation errors
ErrorOpeningReadme=A apÄrut o eroare la deschiderea filei de informare (README).
ErrorRestartingComputer=Instalatorul nu a putut reporni calculatorul. Va trebui sÄ-l reporneĹźti manual.

; *** Uninstaller messages
UninstallNotFound=Fila "%1" nu existÄ. Dezinstalarea nu poate fi fÄcutÄ.
UninstallOpenError=Fila "%1" nu poate fi deschisÄ. Dezinstalarea nu poate fi fÄcutÄ
UninstallUnsupportedVer=Fila "%1" ce conĹŁine jurnalul de dezinstalare este Ă®ntr-un format nerecunoscut de aceastÄ versiune a dezinstalatorului. Dezinstalarea nu poate fi fÄcutÄ
UninstallUnknownEntry=A fost Ă®ntĂ®lnitÄ o intrare necunoscutÄ (%1) Ă®n jurnalul de dezinstalare
ConfirmUninstall=Sigur vrei sÄ Ă®nlÄturi complet %1 Ĺźi componentele sale?
UninstallOnlyOnWin64=AceastÄ instalare poate fi dezinstalatÄ doar pe un sistem Windows 64-biĹŁi.
OnlyAdminCanUninstall=AceastÄ instalare poate fi dezinstalatÄ doar de cÄtre un utilizator cu drepturi de Administrator.
UninstallStatusLabel=AĹźteaptÄ ca %1 sÄ fie Ă®nlÄturat de pe calculator.
UninstalledAll=%1 a fost Ă®nlÄturat cu succes de pe calculator.
UninstalledMost=Dezinstalare completÄ a %1.%n%nAnumite elemente nu au putut fi Ă®nlÄturate. Acestea pot fi Ă®nlÄturate manual.
UninstalledAndNeedsRestart=Pentru a termina dezinstalarea %1, calculatorul trebuie repornit.%n%nVrei sÄ fie repornit acum?
UninstallDataCorrupted=Fila "%1" este stricatÄ (coruptÄ). Dezinstalarea nu poate fi fÄcutÄ

; *** Uninstallation phase messages
ConfirmDeleteSharedFileTitle=Ĺžterg Fila PartajatÄ?
ConfirmDeleteSharedFile2=Sistemul indicÄ faptul cÄ fila partajatÄ urmÄtoare pare sÄ nu mai fie folositÄ de vreun alt program. Vrei ca Dezinstalatorul sÄ ĹźteargÄ aceastÄ filÄ partajatÄ?%n%nDacÄ totuĹźi mai existÄ programe care folosesc fila Ĺźi ea este ĹźtearsÄ, acele programe ar putea sÄ funcĹŁioneze greĹźit. DacÄ nu eĹźti sigur, alege Nu. LÄsarea filei Ă®n sistem nu va produce nici o neplÄcere.
SharedFileNameLabel=Nume FilÄ:
SharedFileLocationLabel=Loc:
WizardUninstalling=Starea DezinstalÄrii
StatusUninstalling=Dezinstalez %1...

; *** Shutdown block reasons
ShutdownBlockReasonInstallingApp=Instalez %1.
ShutdownBlockReasonUninstallingApp=Dezinstalez %1.

; The custom messages below aren't used by Setup itself, but if you make
; use of them in your scripts, you'll want to translate them.

[CustomMessages]

NameAndVersion=%1 versiunea %2
AdditionalIcons=ScurtÄturi suplimentare:
CreateDesktopIcon=CreeazÄ o scurtÄturÄ pe &Birou ("Desktop")
CreateQuickLaunchIcon=CreeazÄ o scurtÄturÄ Ă®n Bara de &Lansare RapidÄ ("Quick Launch")
ProgramOnTheWeb=%1 pe internet
UninstallProgram=DezinstaleazÄ %1
LaunchProgram=LanseazÄ %1
AssocFileExtension=&AsociazÄ %1 cu extensia de file %2
AssocingFileExtension=Asociez %1 cu extensia de file %2...
AutoStartProgramGroupDescription=Pornire:
AutoStartProgram=PorneĹźte automat %1
AddonHostProgramNotFound=%1 nu poate fi gÄsit Ă®n dosarul selectat.%n%nVrei sÄ continui oricum?
