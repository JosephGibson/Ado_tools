---
document type: cmdlet
external help file: AdoToolkit.PowerShell.dll-Help.xml
HelpUri: ''
Locale: fr-CA
Module Name: AdoToolkit
ms.date: 11-30-2026
PlatyPS schema version: 2024-05-01
title: Get-AdoBuildTestError
---

# Get-AdoBuildTestError

## SYNOPSIS

Liste les erreurs des tests en échec d’une exécution de pipeline, avec leurs problèmes connus et leur tendance.

## SYNTAX

### Default (Default)

```
Get-AdoBuildTestError [-InputObject] <AdoBuildTestFailureSet> [-IncludeFlaky]
```

## ALIASES

Aucun alias.

## DESCRIPTION

Émet un objet AdoBuildTestError par erreur de chaque AdoBuildTestFailureSet reçu de Get-AdoBuildTestFailure, de la même façon que la vue Par erreur d’Export-AdoBuildTestFailure regroupe les tentatives en échec de ses tests, et dans le même ordre : les erreurs spécifiques, en commençant par celle qui est l’erreur principale du plus grand nombre de tests, puis les erreurs génériques. Viennent ensuite les erreurs de builds antérieurs de l’historique dont on sait que le build est exempt : chacun de leurs tests qui ont été exécutés dans le build a réussi, ou a échoué avec d’autres erreurs; un test qui a échoué au-delà de testResults.maximumReportedFailures exclut de la liste une erreur qu’il a eue. La commande n’envoie aucune requête et n’a besoin d’aucune connexion : elle lit l’ensemble, ainsi que le fichier de configuration pour reporting.errorRules, reporting.groupLanguages et reporting.knownIssues, qu’elle applique comme le fait le rapport; une entrée de reporting.knownIssues d’une autre collection que celle de l’ensemble ne nomme rien. Chaque erreur précise ses signatures, le texte à indiquer dans le titre ou les balises d’un bogue ou dans reporting.knownIssues, identique dans tous les builds; si un élément de travail la nomme, par une entrée de reporting.knownIssues ou par l’une de ses signatures dans le titre ou les balises d’un élément de travail de l’ensemble, ou si seul un bogue ouvert des tests dont elle est l’erreur principale les suit; et sa tendance au fil des builds de l’historique de l’ensemble : New, StillFailing, Flaky lorsqu’elle est apparue et a disparu tour à tour, Fixed, ou Unknown lorsqu’aucun build antérieur n’en dit rien. Les tests instables, qui ont échoué puis réussi dans chaque phase, travail ou série de tests nommée, sont omis de chaque erreur, et une erreur qu’eux seuls ont eue n’est pas listée, comme dans le rapport, sauf avec -IncludeFlaky.

## EXAMPLES

### Exemple 1

```powershell
Get-AdoBuildTestFailure -BuildId 401 | Get-AdoBuildTestError
```

Liste les erreurs du build 401 dans un tableau qui montre leur tendance, leur statut de problème connu, leurs problèmes connus, leurs décomptes de tests et la ligne de leur message qui nomme l’erreur.

### Exemple 2

```powershell
Get-AdoBuildTestFailure -BuildId 401 | Get-AdoBuildTestError |
    Where-Object { $_.KnownIssueStatus -eq 'None' -and $_.Kind -eq 'Specific' -and $_.PrimaryTestCount -gt 0 } |
    Format-List Signatures, Trend, Tests, Message
```

Liste les erreurs spécifiques des tests du build 401 qu’aucun élément de travail ne nomme et qu’aucun bogue ouvert des tests dont elles sont l’erreur principale ne suit, avec les signatures à indiquer dans un nouveau bogue. Une erreur de builds antérieurs, qu’aucun test du build 401 n’a, a un PrimaryTestCount de 0 et est omise, tout comme une erreur qui n’est l’erreur principale d’aucun test.

### Exemple 3

```powershell
Get-AdoBuildTestFailure -BuildId 401 | Get-AdoBuildTestError | Where-Object Trend -EQ 'Fixed' |
    Select-Object Signature, LastSeenBuild, @{ Name = 'KnownIssues'; Expression = { $_.KnownIssues.Id } }
```

Liste les erreurs corrigées, celles de builds antérieurs dont le build 401 est exempt après une seule suite de builds où elles ont causé des échecs, avec le dernier build où chacune a été vue et les ID des éléments de travail qui la nomment, à fermer.

## PARAMETERS

### -InputObject

Ensemble de tests en échec produit par Get-AdoBuildTestFailure. Accepte l’entrée du pipeline; chaque ensemble produit ses erreurs.

```yaml
Type: AdoToolkit.Core.TestRuns.AdoBuildTestFailureSet
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: 0
  IsRequired: true
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -IncludeFlaky

Inclut les tests instables, qui ont échoué puis réussi dans chaque phase, travail ou série de tests nommée. Sans ce paramètre, ils sont omis de chaque erreur, et une erreur qu’eux seuls ont eue n’est pas listée, comme Export-AdoBuildTestFailure les omet du rapport.

```yaml
Type: System.Management.Automation.SwitchParameter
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

### AdoToolkit.Core.TestRuns.AdoBuildTestFailureSet

## OUTPUTS

### AdoToolkit.Core.Reporting.Errors.AdoBuildTestError

BuildId et BuildNumber, du build dont les tests en échec ont été lus; Signature, la première de Signatures dans l’ordre ordinal, et Signatures, une par formulation de l’erreur, deux lorsque ses formulations anglaise et française ont été réunies; Kind, Specific ou Generic; Rule, la règle qui a nommé l’erreur, par son ID pour une règle intégrée, comme ConnectionRefused, et par son nom pour une règle de reporting.errorRules, vide lorsqu’aucune règle ne l’a nommée; ExceptionType; Message, le message entier de la dernière tentative qui l’a eue dans son premier test, ou, pour une erreur de builds antérieurs, le début du message que la liste des résultats la plus récente a donné; TestCount, les tests qui l’ont eue dans une tentative en échec, et PrimaryTestCount, ceux dont elle est l’erreur principale, 0 pour une erreur de builds antérieurs; Tests, les noms complets de ses tests, en commençant par ceux dont elle est l’erreur principale; KnownIssueStatus, Known, Tracked ou None, et KnownIssues, les éléments de travail qui la nomment pour Known, les bogues ouverts des tests dont elle est l’erreur principale pour Tracked, en commençant par le bogue qui suit le plus grand nombre d’entre eux, chacun étant un AdoTestBug qui, pour un élément de travail que l’ensemble n’a pas lu, n’a que son Id et son WebUrl; Trend; FirstSeenBuild et LastSeenBuild, les ID des builds de l’historique où elle a été vue pour la première et pour la dernière fois; History, un AdoBuildTestErrorHistoryEntry par build de l’historique, le plus ancien en premier, le build courant en dernier, avec BuildId, BuildNumber, IsCurrent, Presence, qui vaut Present, Absent ou Unknown, TestCount et WebUrl, vide lorsque l’historique ne contient aucun build antérieur; TeamProject et CollectionUri. Une erreur s’affiche sous forme de tableau Trend, KnownIssueStatus, KnownIssues, PrimaryTestCount, TestCount et la ligne de Message qui nomme l’erreur et qui, après le `Test method … threw exception:` de MSTest, est la ligne de l’exception.

## NOTES

Nécessite PowerShell 7.6 sous Windows. On connaît un build antérieur par le début des messages d’erreur que donne sa liste des résultats et par l’appel du code propre à chaque test que donne l’arborescence des appels de cette liste : le fait que Server 2020 les répertorie n’a pas été confirmé au travail (V-39, V-44). Une erreur est présente dans un build antérieur lorsque l’un de ces messages se lit comme elle, et une erreur que distingue l’appel du code propre au test exige le même appel lorsque la liste de ce build et le build de l’ensemble en donnent chacun un, et l’un de ses propres tests dans le cas contraire; elle est absente lorsqu’au moins un de ses tests y a été exécuté et qu’aucun ne l’a eue, chaque résultat en échec de ces tests ayant répertorié son message en entier, et non des espaces blancs seulement, et aucun d’eux n’ayant été réexécuté dans sa tâche; sinon, ce build n’en dit rien et ne compte pas. Une erreur de builds antérieurs n’est listée que lorsque chacun de ses tests qui échouent dans le build de l’ensemble l’a donnée dans un message répertorié en entier : un message que la liste a coupé se lit comme un autre texte. Une liste des résultats ne comporte aucun appariement des formulations anglaise et française, si bien que deux formulations ne forment une seule erreur d’un build à l’autre que lorsque le build de l’ensemble les a réunies. Le fait que Server 2020 renvoie les balises et la date de fermeture d’un élément de travail, et en lise un quels que soient son type et son projet, n’a pas été confirmé au travail (V-45).

## RELATED LINKS

[Get-AdoBuildTestFailure](Get-AdoBuildTestFailure.md)

[Export-AdoBuildTestFailure](Export-AdoBuildTestFailure.md)
