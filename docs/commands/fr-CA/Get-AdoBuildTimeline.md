---
document type: cmdlet
external help file: AdoToolkit.PowerShell.dll-Help.xml
HelpUri: ''
Locale: fr-CA
Module Name: AdoToolkit
ms.date: 11-30-2026
PlatyPS schema version: 2024-05-01
title: Get-AdoBuildTimeline
---

# Get-AdoBuildTimeline

## SYNOPSIS

Liste les enregistrements de chronologie d’un build dans l’ordre de l’arbre.

## SYNTAX

### ByBuildId (Default)

```
Get-AdoBuildTimeline [-BuildId] <int> [-Project <string>] [-Connection <AdoConnection>]
```

### ByBuild

```
Get-AdoBuildTimeline -InputObject <AdoBuild> [-Connection <AdoConnection>]
```

## ALIASES

Aucun alias.

## DESCRIPTION

Lit la chronologie Build avec la version 6.0 de l’API et émet les parents avant leurs enfants, en triant les enfants selon order. Tous les enregistrements, y compris les tentatives antérieures, conservent leurs identifiants, ceux de leurs parents, leur valeur identifier, leur historique des tentatives, leurs problèmes et leurs identifiants de journaux. Un build reçu du pipeline fournit son projet. Une autre collection produit une erreur AdoConnectionMismatch avant toute requête.

## EXAMPLES

### Exemple 1

```powershell
Get-AdoBuild -Definition 42 -Latest | Get-AdoBuildTimeline
```

Liste la chronologie du dernier build, y compris les métadonnées des tentatives.

## PARAMETERS

### -BuildId

Identifiant positif du build dans le projet sélectionné.

```yaml
Type: System.Int32
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: ByBuildId
  Position: 0
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -InputObject

Build reçu par valeur depuis Get-AdoBuild. Utilise son projet d’origine et vérifie CollectionUri.

```yaml
Type: AdoToolkit.Core.Builds.AdoBuild
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: ByBuild
  Position: Named
  IsRequired: true
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Project

Nom du projet. Par défaut, utilise le projet de la connexion active. Pour les objets reçus du pipeline, utilise leur projet d’origine.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: ByBuildId
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Connection

Connexion explicite, prioritaire sur la connexion active de l’espace d’exécution.

```yaml
Type: AdoToolkit.Core.Connections.AdoConnection
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### CommonParameters

Prend en charge les paramètres communs, dont ErrorAction, ErrorVariable, Verbose et Debug.

## INPUTS

### AdoToolkit.Core.Builds.AdoBuild

## OUTPUTS

### AdoToolkit.Core.Builds.AdoTimelineRecord

Id, ParentId, Type, Name, Order, State, Result, StartTime, FinishTime, Attempt, Identifier, PreviousAttempts, ErrorCount, WarningCount, Issues, LogId, BuildId, TeamProject et CollectionUri. TeamProject est le projet du build dont la chronologie contient l’enregistrement, de sorte que Save-AdoBuildLog enregistre depuis ce projet le journal d’un enregistrement qui lui est transmis dans le pipeline.

## NOTES

Nécessite PowerShell 7.6 sous Windows et Azure DevOps Server 2020. Les types d’enregistrements de la chronologie et les champs de nouvelle tentative restent à confirmer sur le serveur (V-11).

## RELATED LINKS

[Get-AdoBuild](Get-AdoBuild.md)
