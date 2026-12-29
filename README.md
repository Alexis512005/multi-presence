# Multi Presence

Une seule appli qui affiche sur ton profil Discord ce que tu fais dans **F1 24**, **F1 25** (et son extension 2026), **Elite Dangerous**, **Euro Truck Simulator 2**, **American Truck Simulator**, **Hogwarts Legacy**, **Blade & Sorcery**, **Star Citizen**, **Star Wars Jedi: Fallen Order** et **Survivor**, **Star Wars: Galactic Racer**, **X4: Foundations**, les **Sniper Elite** et les **Sniper Ghost Warrior**. Tu peux aussi ajouter tes propres jeux. Rien n'est injecté dans les jeux. Beat Saber n'est pas géré, car un mod s'en charge déjà.

L'appli reconnaît toute seule le jeu lancé. Si plusieurs jeux tournent, le dernier lancé est affiché.

Elle remplace l'ancienne appli « F1 24 Rich Presence ». Si celle-ci tourne encore au premier lancement, Multi Presence propose de la fermer et reprend son réglage « Lancer avec Windows ».

## Ce qui s'affiche

**F1 24 et F1 25**

| Situation | Ligne 1 | Ligne 2 | Chrono |
|---|---|---|---|
| Course | `Course · Monaco` (ou `Sprint`) | `P3/20 · Tour 24/78 · 🟡 Mediums`, `🔧 Aux stands`, `🚨 Safety car` / `VSC` | temps écoulé |
| Fin de course (5 minutes, ou jusqu'à la session suivante) | `Course · Monaco` | `🏁 Arrivée P3 (départ P8)`, `Abandon`, `Disqualifié` | — |
| Essais / qualifs | `Q3 · Silverstone` | `P2 · ⏱️ 1:26.718 · Tour lancé` (ou `Au garage`) | temps restant |
| Contre-la-montre | `Contre-la-montre · Spa-Francorchamps` | `⏱️ Meilleur tour 1:44.123` | temps écoulé |
| Salon en ligne | `Salon multijoueur` | `4 joueurs` | — |

Au survol : drapeau et nom du circuit, mode de jeu, écurie, météo.

**Elite Dangerous**

| Situation | Ligne 1 | Ligne 2 |
|---|---|---|
| Amarré | `⚓ Amarré · Jameson Memorial`, `⚓ Amarré · porte-vaisseaux Odyssey` | `Tir · Kestrel Mk II` |
| Voyage | `🚀 En super-navigation`, `🌌 Saut vers Ratraii` | `Tir · Kestrel Mk II · 2 sauts → Colonia` |
| Planète | `🪐 Survol · …`, `🪐 Posé · …`, `🚙 En Scarabée VRS · …` | système et vaisseau |
| À pied | `🚶 À pied · …`, `🧬 Exobiologie · …` | système et vaisseau |
| Action | `⚔️ En combat`, `⛏️ Minage · …`, `🚕 En navette` | système et vaisseau |

Au survol : nom du CMDR, nom du vaisseau, mode (jeu ouvert, solo, groupe privé), escadrille.
Le nom d'un porte-vaisseaux n'apparaît que pour le tien ; pour les autres, c'est l'immatriculation.

**Euro Truck Simulator 2 / American Truck Simulator**

| Situation | Ligne 1 | Ligne 2 |
|---|---|---|
| Livraison | `🚚 Phoenix → Las Vegas` | `Tracteurs (18 t) · 250 mi restants · 55 mph` |
| Sans livraison | `🚚 Sans livraison` | `Peterbilt 579 · 55 mph` |
| Sans plugin de télémétrie | `Au volant` | — |

La vitesse est arrondie à 5 près et disparaît à l'arrêt, en pause ou en marche arrière. Elle a quelques secondes de retard : Discord limite le nombre de mises à jour.

**Hogwarts Legacy**

| Situation | Ligne 1 | Ligne 2 |
|---|---|---|
| En jeu | `📍 Poudlard · salle commune de Poufsouffle`, `📍 Pré-au-Lard`, `🧹 Dans les Highlands` | `📜 The Man Behind the Moons`, `🧭 Exploration libre` |
| Avant la première sauvegarde | `🪄 Elinor Blackwood` | `Poufsouffle · niveau 40` |

Au survol : personnage, maison et niveau.
Le jeu n'envoie rien en direct : la présence se met à jour à chaque sauvegarde, automatique (toutes les quelques minutes) ou manuelle. Les lieux viennent des noms internes du jeu : seuls ceux dont le nom français est sûr sont affichés en détail, les autres deviennent `Dans les Highlands`. Les quêtes gardent leur titre anglais d'origine.

**Blade & Sorcery**

| Situation | Ligne 1 | Ligne 2 |
|---|---|---|
| En jeu | `🏠 Maison`, `⚔️ Citadelle`, `⚔️ Ruines dalgariennes`, `🛒 La Manne du Baron` | `Sandbox`, `Chasse aux cristaux`, `Survie`, `Vagues d'ennemis` |

Au survol : ennemis vaincus et morts du personnage joué (mis à jour en quittant un niveau).
Les noms des niveaux viennent des textes français du jeu. Les niveaux ajoutés par des mods gardent le nom donné par leur auteur.

**Star Citizen**

| Situation | Ligne 1 | Ligne 2 |
|---|---|---|
| Lieu connu | `📍 Area18 · ArcCorp`, `📍 Baijini Point` | `Vaisseau : Crusader C1 Spirit`, `À pied` |
| Destination quantique choisie | `🌌 Cap sur Lorville · Hurston`, `🌌 Cap sur une station spatiale` | `Vaisseau : …` |
| Destination pas encore connue | `🌌 Voyage quantique depuis Area18 · ArcCorp` | `Vaisseau : …` |
| Lieu approximatif, à l'arrivée en jeu | `📍 ArcCorp` | — |
| Lieu inconnu | `🚀 Dans l'univers persistant` | `Vaisseau : …` |

Au survol : le système (Stanton, Pyro…).
Le lieu est le dernier que le jeu a noté dans son journal : arrivée d'un voyage quantique, ouverture de l'inventaire… Avant ça, l'appli affiche la planète de la juridiction où tu es. Entre deux, il peut avoir un peu de retard. Depuis la version 5.0, le jeu ne donne qu'un numéro de destination : l'appli apprend le nom au premier trajet, et l'affiche aux suivants jusqu'à la fin de la partie. Pendant la compilation des shaders par le lanceur, rien n'est affiché.

**Star Wars Jedi: Fallen Order et Survivor**

| Situation | Ligne 1 | Ligne 2 |
|---|---|---|
| Fallen Order | `📍 Ilum · Cavernes de cristal` | `Histoire terminée` |
| Survivor | `📍 Koboh`, `📍 Jedha`, `🌌 Dans l'hyperespace` | `Nouvelle partie + · 10 h de jeu` |
| Avant la première sauvegarde | `En jeu` | — |

La planète vient des sauvegardes : elle se met à jour quand le jeu sauvegarde, par exemple à un point de méditation. Fallen Order donne la zone dans la langue du jeu, Survivor seulement la planète.

**Star Wars: Galactic Racer**

| Situation | Ligne 1 | Ligne 2 |
|---|---|---|
| Course | `🚦 Sur la ligne de départ · Crait`, `🏁 En course · Lantaana`, `🏆 Course terminée · Jakku` | `Podracers`, `Multijoueur` |
| Entre les courses | `🔧 Au paddock · Ando Prime`, `Dans les menus` | `Dernière course : Jakku, P2` (campagne), `Dernière course : Crait, record 2:46.750` (épreuve chronométrée) |

En direct : l'appli lit la liste d'étapes que le jeu écrit pour son rapporteur d'erreurs. Pendant la course, le chrono de Discord part du feu vert (il continue si tu mets en pause). La place à l'arrivée et le record viennent des sauvegardes, quelques secondes après la course. La place pendant la course et le nom du circuit ne figurent pas dans ces fichiers, et le résultat en multijoueur n'est pas affiché.

**X4: Foundations**

| Situation | Ligne 1 | Ligne 2 |
|---|---|---|
| Après une sauvegarde | `📍 Grand Echange I` | `Zoé Karel · 25 h de jeu` |
| Avant la première sauvegarde | `En jeu` | — |

Le secteur vient des sauvegardes (automatiques, rapides ou manuelles), avec son nom français lu dans les fichiers du jeu.

**Sniper Elite et Sniper Ghost Warrior**

| Situation | Ligne 1 |
|---|---|
| Jeu ouvert | `🎯 En jeu` |
| Sniper Elite 4, après une sauvegarde de mission | `🎯 Viaduc de Regilino`, `🎯 Target Führer`… |

Jeux reconnus : Sniper Elite, V2, V2 Remastered, 3, 4, 5, Resistance, VR, Nazi Zombie Army 1 et 2 ; Sniper Ghost Warrior 1, 2, 3, Contracts et Contracts 2.
Seul Sniper Elite 4 donne sa mission. Les autres n'ont pas de données lisibles : ils affichent leur nom, leur image et le chrono, même dans leurs menus.

Dans les menus, les autres jeux affichent `Dans les menus`. Jeu fermé, la présence disparaît.

## Le carrousel

Toutes les 30 secondes, la présence change de page, puis revient aux infos de base. Le chrono ne bouge pas.

| Jeu | Pages en plus |
|---|---|
| Star Citizen | contrat en cours et objectif : `📋 2 contrats en cours`, `Livrez 283 SCU de Hydrogen à …` |
| Elite Dangerous | chantier de colonisation (`🏗️ Chantier : Fozard Platform`, `Avancement 54 %`), mission, commandant et vaisseau |
| F1 24, F1 25 | écurie, mode et météo ; vitesse de pointe de la session (`🚀 Pointe 342 km/h`), avec le meilleur tour et l'usure des pneus en course |
| ETS 2 / ATS | camion et cargaison |
| Hogwarts Legacy | personnage, maison et niveau |
| Blade & Sorcery | ennemis vaincus et morts |

Une page n'apparaît que s'il y a quelque chose à montrer. Star Wars Jedi, Galactic Racer, X4 et Sniper n'ont pas de page en plus : tout tient déjà sur la page de base.
Seuls les contrats, missions et chantiers vus depuis le lancement du jeu ont un nom.

Pour changer la durée : `"carouselSeconds": 30` dans `config.json` (10 au minimum, `0` pour couper le carrousel).

## Installation

### 1. L'application Discord (une seule fois)

1. Sur <https://discord.com/developers/applications> → **New Application** → **Create**.
2. Dans **General Information**, copie l'**Application ID**.
3. Lance **`MultiPresence.exe`**, double-clique sur son icône près de l'horloge et colle l'ID dans `"discordAppId": ""`, puis enregistre.

**Une seule application suffit pour tous les jeux** : l'appli envoie à Discord le nom et l'image de chaque jeu.

Facultatif : sur le portail, tu peux renommer ton application « Multi Presence » et lui donner l'icône `assets\multi-presence.png`.

Clic droit sur l'icône → **Aperçu sans le jeu (1 min)** : ton profil affiche tour à tour F1 24, Elite, ATS, Hogwarts Legacy, Blade & Sorcery, Sniper Elite 4, Star Citizen et Jedi: Survivor. Clic droit → **Lancer avec Windows** pour ne plus y penser.

### 2. Chaque jeu

**Elite Dangerous** : rien à faire. L'appli lit le journal que le jeu écrit dans `Parties enregistrées\Frontier Developments\Elite Dangerous`.

**Hogwarts Legacy** : rien à faire. L'appli lit les sauvegardes dans `%LOCALAPPDATA%\Hogwarts Legacy\Saved\SaveGames`.

**Blade & Sorcery** : rien à faire. L'appli lit le journal du jeu (`AppData\LocalLow\Warpfrog\BladeAndSorcery\Player.log`) et tes personnages dans `Documents\My Games\BladeAndSorcery`.

**Star Citizen** : rien à faire. L'appli lit seulement `Game.log`, le journal que le jeu écrit, et ne touche pas au programme. Elle trouve le dossier du jeu grâce au lanceur RSI.

**Star Wars Jedi, Galactic Racer, X4, Sniper Elite, Sniper Ghost Warrior** : rien à faire.

**F1 24** : Paramètres → Télémétrie → UDP **activée**, IP **127.0.0.1**, port **20777**, format **2024**. Pour **F1 25**, mêmes réglages ; les formats **2024**, **2025** et **2026** marchent tous (garde **2024** si tu renvoies aussi la télémétrie au bridge des overlays). En VR, le jeu a des réglages séparés : vérifie-les aussi une fois en jeu avec le casque.

**ETS 2 / ATS** : le jeu ne donne sa télémétrie qu'à un plugin. Sans lui, Discord affiche seulement le jeu, `Au volant` et le chrono. Pour le trajet, la cargaison et la distance :

1. Télécharge `release_v_1_12_1.zip` sur **[scs-sdk-plugin](https://github.com/RenCloud/scs-sdk-plugin/releases)**.
2. Jeu fermé, copie `Win64\scs-telemetry.dll` dans `…\steamapps\common\American Truck Simulator\bin\win_x64\plugins\` (pareil pour `Euro Truck Simulator 2`). Crée le dossier `plugins` s'il n'existe pas.
3. Lance le jeu et accepte le message sur les fonctions SDK.

Multi Presence lit le plugin directement, aucun autre programme n'est nécessaire. L'overlay camion utilise le même plugin, mais il lui faut en plus [scs-telemetry-json-service](https://github.com/dichternebel/scs-telemetry-json-service/releases/latest).

### 3. Dans Discord

**Paramètres → Confidentialité des activités → Partager ton activité** doit être activé. Il faut l'appli Discord de bureau, pas la version navigateur.

## Réglages (`config.json`)

Ils s'appliquent dès que tu enregistres. En cas d'erreur de syntaxe, une bulle le signale et les réglages précédents restent actifs. Les textes se mettent toujours entre guillemets.

**Généraux**

| Réglage | Défaut | Rôle |
|---|---|---|
| `discordAppId` | `""` | Application ID Discord |
| `showTimer` | `true` | chrono |
| `showInMenus` | `true` | `false` : rien n'est affiché dans les menus |
| `carouselSeconds` | `30` | durée de chaque page du carrousel, `0` pour le couper |
| `buttons` | « Regarder le live » | jusqu'à 2 boutons `{ "label": "…", "url": "https://…" }`. Tu ne vois pas tes propres boutons, seuls les autres les voient |

**Dans chaque section `f1`, `f125`, `elite`, `ets2`, `ats`, `hogwarts`, `blade`, `starCitizen`**

| Réglage | Rôle |
|---|---|
| `enabled` | `false` : l'appli ignore ce jeu |
| `name` | nom affiché après « Joue à » |
| `image` | adresse `https://…` d'une image, ou nom d'une image ajoutée dans **Rich Presence → Art Assets** sur le portail Discord. Si l'image n'existe pas, Discord affiche l'icône de l'application. Par défaut : l'affiche Steam du jeu. Un fichier du PC ne peut pas être utilisé directement |
| `process` | nom du programme du jeu |

**F1 24 (`f1`) et F1 25 (`f125`)**

La section `f125` n'a que les réglages communs (`enabled`, `name`, `image`, `process`). Tout ce qui suit se règle dans `f1` et vaut pour les deux jeux.

| Réglage | Défaut | Rôle |
|---|---|---|
| `udpPort` | `20777` | port UDP réglé dans le jeu |
| `forwardTo` | `[]` | renvoi de la télémétrie vers d'autres applis (voir plus bas) |
| `showFlags`, `showPosition`, `showLapTimes`, `showTyres`, `showTeam`, `showWeather`, `showSpeed` | `true` | affiche ou masque chaque élément (`showSpeed` : vitesse de pointe) |

**Elite Dangerous (`elite`)**

| Réglage | Défaut | Rôle |
|---|---|---|
| `showLocation` | `true` | `false` masque système, planète, station et destination. Utile en jeu ouvert si tu ne veux pas qu'on te retrouve |
| `showRoute` | `true` | sauts restants et destination |
| `showShip` | `true` | type et nom du vaisseau |
| `showCommander` | `true` | nom du CMDR |
| `showMissions` | `true` | pages mission et chantier du carrousel |
| `journalDir` | `""` | dossier du journal, s'il n'est pas à l'emplacement habituel |

**Camions (`ets2`, `ats`)**

| Réglage | Défaut | Rôle |
|---|---|---|
| `showJob` | `true` | trajet, cargaison et distance |
| `showTruck` | `true` | marque et modèle du camion |
| `showSpeed` | `true` | vitesse du moment, en km/h (ETS 2) ou en mph (ATS) |
| `telemetryUrl` | `""` | vide : lit le plugin. Sinon, adresse d'un service de télémétrie à utiliser à la place |

**Hogwarts Legacy (`hogwarts`)**

| Réglage | Défaut | Rôle |
|---|---|---|
| `showPlace` | `true` | lieu |
| `showQuest` | `true` | quête suivie |
| `showCharacter` | `true` | nom, maison et niveau du personnage |
| `saveDir` | `""` | dossier `SaveGames`, s'il n'est pas à l'emplacement habituel |

**Blade & Sorcery (`blade`)**

| Réglage | Défaut | Rôle |
|---|---|---|
| `showLevel` | `true` | niveau |
| `showMode` | `true` | mode (Sandbox, Chasse aux cristaux, Survie…) |
| `showStats` | `true` | ennemis vaincus et morts |
| `logFile` | `""` | journal `Player.log`, s'il n'est pas à l'emplacement habituel |
| `saveDir` | `""` | dossier des personnages (`*.chr`), s'il n'est pas à l'emplacement habituel |

**Star Citizen (`starCitizen`)**

| Réglage | Défaut | Rôle |
|---|---|---|
| `showLocation` | `true` | `false` masque le lieu, la destination et le système. Utile si tu ne veux pas qu'on te retrouve |
| `showShip` | `true` | vaisseau que tu utilises |
| `showContracts` | `true` | page contrat du carrousel |
| `logFile` | `""` | `Game.log`, si l'appli ne le trouve pas |

**Autres jeux (`others`)**

Les Star Wars, X4 et les Sniper sont dans cette section, un bloc par jeu. Tu peux y ajouter n'importe quel jeu :

```json
"others": {
  "monJeu": { "name": "Mon Jeu", "process": "monjeu.exe", "image": "https://…", "text": "En jeu" }
}
```

| Réglage | Rôle |
|---|---|
| `process` | nom du programme, visible dans le Gestionnaire des tâches (onglet Détails). Plusieurs noms : `"jeu.exe, jeu_dx12.exe"`. `*` remplace n'importe quoi : `"jeu*"` |
| `text` | texte de la ligne 1 |
| `enabled`, `name`, `image` | comme pour les autres jeux |

Pour l'image d'un jeu Steam : `https://cdn.cloudflare.steamstatic.com/steam/apps/NUMÉRO/library_600x900.jpg`, avec le numéro présent dans l'adresse de sa page Steam.

Quand un nouveau jeu est ajouté à l'appli, sa section est écrite dans `config.json` au lancement suivant (l'ancien fichier est gardé dans `config.json.bak`).

## F1 24 avec le bridge des overlays ou SimHub

F1 24 n'envoie sa télémétrie qu'à un seul port. Cette appli la reçoit sur 20777 et en renvoie une copie :

- dans `config.json`, section `f1` : `"forwardTo": ["127.0.0.1:20778"]`
- l'autre appli écoute sur 20778 : pour le bridge, utilise le raccourci **Lancer-bridge (port 20778)**.

Le jeu reste réglé sur 20777. F1 25 est renvoyé de la même façon, mais l'autre appli doit savoir lire son format : le bridge des overlays n'accepte que le format 2024, à choisir alors dans les réglages de F1 25. Elite, ETS 2 et ATS ne sont pas concernés : le bridge et cette appli peuvent les lire en même temps.

## Dépannage

| Message dans le menu de l'icône | Solution |
|---|---|
| `mets ton Application ID dans config.json` | étape 1 |
| `Application ID refusé` | l'ID copié n'est pas le bon |
| `Discord n'est pas lancé` | ouvre l'appli Discord de bureau |
| `F1 24 : lancé, pas encore de télémétrie reçue` | vérifie les réglages du jeu, puis entre en piste : il n'envoie rien dans les menus |
| `F1 24 : format UDP … reçu` | **Format UDP** sur **2024** dans le jeu |
| `journal introuvable` | indique le dossier dans `elite.journalDir` |
| `Hogwarts Legacy : en attente de la première sauvegarde` | normal au lancement : le lieu apparaît à la première sauvegarde automatique, ou fais une sauvegarde manuelle |
| `sauvegardes introuvables` | indique le dossier dans `hogwarts.saveDir` |
| `Blade & Sorcery : journal introuvable` | indique le fichier dans `blade.logFile` |
| `Star Citizen : préparation du jeu…` | normal pendant la compilation des shaders. Si ça reste en partie, indique le fichier dans `starCitizen.logFile` |
| `lancé, sans télémétrie` (ETS 2 / ATS) | plugin absent, voir « Chaque jeu ». Si `log.txt` parle de révision, le plugin n'est pas en version 1.12 |

Le journal (`log.txt`, menu **Ouvrir le journal**) note chaque présence envoyée et chaque problème.

## Recompiler

`build.bat` recompile l'exe à partir de `src\` (il faut le SDK .NET 10). Quitte l'appli avant.

Pour les tests : `--dry-run` (n'envoie rien à Discord et écrit les présences dans `log.txt`), `--demo`, `--port N` (F1 24), `--config FICHIER`.
