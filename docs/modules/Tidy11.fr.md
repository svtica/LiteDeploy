# Module Tidy11

*[English version](Tidy11.md)*

`modules/Tidy11.ps1` garde les postes Windows 11 libres de Copilot, de Recall et des autres
fonctions grand public dont une organisation ne veut pas. Il reprend la configuration de référence
du projet [Tidy11](https://github.com/svtica/Tidy11) (mêmes clés que ses préréglages et que sa
remédiation Intune), vérifiée sur Windows 11 24H2 (build 26100), 25H2 (26200),
26H2 (26300) et 26H1 (28000).

La configuration est dans le module : rien à déposer dans le cache d'installateurs partagé, rien à
télécharger. Comme tout module livré, il est signé avec la version de LiteDeploy et exécuté en
SYSTEM par le worker (voir [modules.md](../modules.md), en anglais).

## Ce qu'il fait

| Action | |
|---|---|
| *Check* | Compare les politiques machine (HKLM), les services, les valeurs des usagers connectés, les paquets à retirer et la fonctionnalité Recall avec les réglages choisis. `uptodate` quand tout correspond ; `outdated` avec le nombre d'écarts et les premiers (`AllowTelemetry`, `user:BingSearchEnabled`, `service:DiagTrack`, `package:Microsoft.BingNews`...). |
| *Update* | Applique les réglages choisis : HKLM, chaque ruche d'usager chargée, le profil par défaut (nouveaux profils), services, tâches planifiées, retrait des paquets, fonctionnalité Recall. Vérifie ensuite de nouveau : `uptodate`, ou `error` avec ce qui diffère encore. Code de sortie 3010 quand la fonctionnalité Recall demande un redémarrage. |
| *Install* | Non offert : il n'y a rien à installer. |

Aucun processus n'est fermé et l'ordinateur n'est jamais redémarré. Certains changements prennent
effet au redémarrage (Recall, politiques des agents) ou à la prochaine ouverture de session (barre
des tâches, menu contextuel).

Le worker refuse les serveurs sauf si *Include servers* est coché, comme pour tout module ; la
configuration vise les postes de travail.

## Préréglages et réglages

Chaque réglage vaut `preset` (la réponse du préréglage, par défaut), `yes` (appliqué) ou `no` (laissé
tel quel : le module n'y touche pas). Chaque description dit ce que fait `yes`. `Mode` et `Preset` sont des
listes. La valeur `default` de la version 1.0.48 est encore lue comme `preset`.

| Préréglage | Réglages actifs |
|---|---|
| `Safe` (par défaut) | Tous les réglages sauf le retrait de paquets. Pensé pour les postes corporatifs : services Xbox et Game DVR compris |
| `Full` | Tous les réglages, retrait de paquets compris (`RemoveAIPackages`, `RemoveConsumerApps`) |
| `AIOnly` | `RemoveCopilotApp`, `PaintAI`, `NotepadAI`, `EdgeAI`, `OfficeCopilot` |

| Paramètre | Safe | Full | AIOnly | Effet |
|---|---|---|---|---|
| `Mode` | | | | `Apply` (par défaut) ou `Revert` (voir *Retour arrière*) |
| `Preset` | | | | `Safe`, `Full` ou `AIOnly` |
| `RemoveCopilotApp` | yes | yes | yes | Politique Microsoft `RemoveMicrosoftCopilotApp` (machine et usager) : désinstallation unique de l'application Copilot là où l'usager ne l'a pas installée lui-même et ne l'a pas lancée récemment (25H2 avec la mise à jour d'avril 2026, 26H1, 26H2). Pro, Entreprise, Éducation |
| `PaintAI` | yes | yes | yes | Paint : Cocreator, Image Creator, remplissage et effacement génératifs, suppression de l'arrière-plan |
| `NotepadAI` | yes | yes | yes | Bloc-notes : `WindowsNotepad\DisableAIFeatures` (Bloc-notes 11.2503 ou plus récent) |
| `EdgeAI` | yes | yes | yes | Edge : `EdgeCopilotEnabled=0`, barre latérale, contexte de la page, Compose, recherche IA dans l'historique, thèmes IA, API d'IA intégrées, icône Microsoft 365 Copilot Chat, navigation avec Copilot, actions de Cowork |
| `OfficeCopilot` | yes | yes | yes | Applications Microsoft 365 : politique machine `disablecopilot`, bascules par usager de Word, Excel, PowerPoint, OneNote et Outlook |
| `Telemetry` | yes | yes | no | Niveau de télémétrie le plus bas de l'édition (0 Entreprise/Éducation, 1 Pro, 2 Famille), nom de l'appareil non transmis, `DiagTrack` et `dmwappushservice` désactivés, tâches Application Experience, Autochk, CEIP, DiskDiagnostic et Feedback désactivées, demandes de commentaires et suivi des lancements d'applications désactivés, inventaire des dépendances des applications désactivé (26H2) |
| `ErrorReporting` | yes | yes | no | Rapport d'erreurs Windows désactivé (politique et tâches) |
| `Ads` | yes | yes | no | Windows à la une (Spotlight), suggestions et applications installées en silence, contenu grand public et notifications de compte, identifiant de publicité, expériences personnalisées, recommandations du menu Démarrer, application Prise en main (26H2) |
| `ActivityHistory` | yes | yes | no | Historique des activités ni recueilli ni envoyé |
| `Location` | yes | yes | no | Services de localisation désactivés (`lfsvc` aussi). Le fuseau horaire automatique cesse de fonctionner |
| `Widgets` | yes | yes | no | Widgets (actualités et intérêts) désactivés, panneau et écran de verrouillage compris |
| `WebSearch` | yes | yes | no | Aucun résultat ni suggestion Bing dans la recherche du menu Démarrer |
| `ContextMenu` | yes | yes | no | Menu contextuel complet (classique) de l'Explorateur de fichiers, par usager |
| `EdgeTweaks` | yes | yes | no | Edge : pas de pages de première exécution, pas de démarrage accéléré, pas d'exécution en arrière-plan |
| `OfficeTelemetry` | yes | yes | no | Télémétrie des applications Microsoft 365 désactivée. Les expériences connectées (coédition, Designer...) sont conservées, contrairement à la GUI de Tidy11 |
| `Xbox` | yes | yes | no | `XblAuthManager`, `XblGameSave`, `XboxNetApiSvc` désactivés. `XboxGipSvc` n'est pas touché : d'autres manettes et certains périphériques USB l'utilisent |
| `GameDVR` | yes | yes | no | Enregistrement de la Game Bar désactivé (politique machine, réglages des usagers) |
| `StartupDelay` | yes | yes | no | Applications de démarrage ouvertes dès l'ouverture de session : aucun délai, aucune attente que l'ordinateur soit au repos (`StartupDelayInMSec=0`, `WaitForIdleState=0`, par usager). Non documenté officiellement par Microsoft |
| `RemoveAIPackages` | no | yes | no | Désinstalle `Microsoft.Copilot`, `Microsoft.Windows.Ai.Copilot.Provider`, `Microsoft.MicrosoftOfficeHub` (l'application Microsoft 365 Copilot) et désactive la fonctionnalité facultative `Recall` |
| `RemoveConsumerApps` | no | yes | no | Désinstalle Bing Actualités, Bing Météo, Bing Search, Solitaire Collection, Clipchamp, Teams personnel (`MicrosoftTeams` ; Teams pour le travail, `MSTeams`, est conservé), Obtenir de l'aide, Astuces, Hub de commentaires, applications Xbox, Films et TV, Portail de réalité mixte, Skype, Cortana |
| `ExtraPackages` | vide | vide | vide | Autres paquets à désinstaller (voir *Retrait de paquets*) ; ne suit pas le préréglage |

Toujours appliqués, peu importe le préréglage : Windows Copilot (politique, bouton de la barre des
tâches, *Ask Copilot* dans l'Explorateur), navigation intégrée et actions de Cowork de
l'application de bureau Copilot (version 152 ou plus récente), Recall (analyse des données, captures, exportation),
Click to Do, l'agent des Paramètres, les espaces de travail et connecteurs d'agents, locaux et
distants (politiques à trois valeurs, `2` = désactivation forcée), l'accès des applications à l'IA
générative et aux modèles d'IA du système, l'écran de configuration de Microsoft 365 Copilot à
l'ouverture de session (26H2), les données de saisie et d'écriture manuscrite.

Non inclus (GUI de Tidy11 seulement) : blocage des comptes Microsoft, disposition de la barre des
tâches, blocages par pare-feu, applications classiques.

## Retrait de paquets

- Les paquets sont retirés pour tous les usagers (`Remove-AppxPackage -AllUsers`) et des paquets
  provisionnés (`Remove-AppxProvisionedPackage`) : les nouveaux profils ne les récupèrent pas.
- *Check* indique `outdated` tant qu'un de ces paquets est de nouveau installé ou provisionné
  (réinstallé à partir du Store, ramené par une mise à jour de fonctionnalités) : le prochain
  *Update* le retire de nouveau.
- Les paquets de type framework et ceux que Windows marque comme non supprimables ne sont jamais
  touchés.
- `ExtraPackages` : noms de paquets (le `Name` de `Get-AppxPackage`) séparés par `;`, au moins
  4 caractères, lettres, chiffres, `.`, `-` et `_` ; un `*` à la fin correspond au début du nom.
  Exemple : `Contoso.ExampleGame;Fabrikam.Example*`. Un nom qui pourrait correspondre à un paquet
  protégé est refusé, et le module signale une erreur sans rien changer : Store, Programme
  d'installation d'application (winget), frameworks (`Microsoft.VCLibs*`, `Microsoft.UI.Xaml*`,
  `Microsoft.NET.*`, `Microsoft.WindowsAppRuntime*`), Teams pour le travail (`MSTeams`), Edge,
  paquets d'ouverture de session et du système (`Microsoft.Windows.*`, `MicrosoftWindows.*`,
  `windows.*`...).
- Trouver le nom d'un paquet sur un poste de test :
  ```powershell
  Get-AppxPackage -AllUsers | Sort-Object Name | Select-Object Name, Version, NonRemovable
  ```
- La fonctionnalité facultative Recall est désactivée avec `Disable-WindowsOptionalFeature` ;
  quand Windows demande un redémarrage, le module le signale et sort avec le code 3010.
- **Irréversible par le module** : `Revert` ne réinstalle jamais un paquet. Le réinstaller à
  partir du Microsoft Store ou avec winget, ou réactiver Recall dans *Fonctionnalités
  facultatives*.

## Usagers et profils

- Les valeurs machine s'appliquent tout de suite à tous les usagers.
- Les valeurs usager vont dans les ruches chargées pendant l'exécution (usagers connectés) et dans
  le profil par défaut (nouveaux profils). Un profil qui n'est pas chargé les reçoit à une
  exécution ultérieure, pendant que son usager est connecté. *Check* ne lit que les ruches
  chargées.
- Les valeurs que Tidy11 1.0 écrivait dans les politiques usager pour les politiques d'agents
  (qui n'existent que pour la machine) sont retirées.

## Éditions et versions de Windows

- Microsoft documente les politiques de l'agent des Paramètres et des agents pour Entreprise et
  Éducation ; Pro peut les ignorer. Tous les autres réglages s'appliquent à Pro.
- `RemoveMicrosoftCopilotApp` exige 25H2 avec la mise à jour d'avril 2026, 26H1 ou 26H2 ; les builds
  plus anciens l'ignorent (le réglage `RemoveAIPackages` retire quand même l'application).
- 26H2 partage le code de 24H2 et 25H2 et s'active par un petit paquet d'activation ; ses nouvelles
  politiques sont écrites sur tous les builds, les plus anciens les ignorent.
- 26H1 n'est livré que sur les nouvelles plateformes matérielles ; les clés sont les mêmes qu'en
  24H2 et 25H2. Le message de *Check* donne le build et l'édition de chaque ordinateur.

## Retour arrière

`Mode=Revert` : *Check* indique `outdated` tant qu'il reste des valeurs des réglages choisis ;
*Update* retire les valeurs machine et usager, remet les services à leur type de démarrage Windows
(`DiagTrack` automatique, les autres manuel), réactive les tâches et supprime la clé de classe du
menu contextuel classique. Les paquets ne sont pas réinstallés.

Un réglage passé de `yes` à `no` est laissé tel quel sur les ordinateurs : le module ne retire
jamais ce qu'il ne gère plus (une GPO peut imposer la même valeur). Pour le retirer, faire
*Update checked* avec `Mode=Revert`, puis de nouveau avec `Mode=Apply` et les nouvelles valeurs ;
ou utiliser *REVERT* de la GUI de Tidy11 pour cette catégorie sur un ordinateur.

## Mise en service

1. *Software catalog...* > *Add module* > `Tidy11`, puis *Parameters...* (une seule ligne : le
   module n'a pas d'instances, les mêmes valeurs s'appliquent à chaque ordinateur visé).
2. Commencer avec `Preset=Safe`. Lancer *Check* sur un ou deux ordinateurs de test : le message
   énumère les écarts.
3. *Update checked* sur ces ordinateurs ; fermer et rouvrir la session (ou redémarrer), vérifier
   que les applications habituelles fonctionnent toujours (Microsoft 365, Teams, Edge, applications
   métier).
4. Ajouter `module:Tidy11` au profil des mises à jour planifiées : un ordinateur qui dérive après
   une mise à jour de fonctionnalités est corrigé à l'exécution suivante.
5. `Full` ou `ExtraPackages` : mêmes étapes, d'abord sur un ordinateur de test ; le retrait de
   paquets n'est pas annulé par `Revert`.

## Dépannage

| Message | Signification |
|---|---|
| `Parameter ExtraPackages: '...' is refused, it can match protected packages` | Un nom ou un motif de `ExtraPackages` recoupe un paquet protégé : indiquer le nom exact du paquet à retirer |
| `Parameter ...: '...' is not preset, yes or no` | Valeur tapée à la main dans les réglages : la choisir dans la liste |
| `Baseline applied, but N setting(s) still differ` | Une valeur n'a pas pu être écrite (politique imposée par une GPO avec une autre valeur, protection contre les falsifications, paquet en cours d'utilisation) : la liste les nomme ; une GPO l'emporte à son prochain rafraîchissement |
| `package:<Nom>` après un *Update* | Le paquet n'a pas pu être retiré pour tous les usagers (usager connecté qui l'utilise, paquet marqué comme faisant partie de Windows) ; l'avertissement donne la raison |
| `Default profile not loaded` | La ruche du profil par défaut est utilisée ou absente ; les nouveaux profils ne recevront les valeurs usager qu'à une exécution ultérieure |
