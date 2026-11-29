# SonarCloud

> Decided by the owner on 2026-11-29 (#1370).

SonarCloud (SonarQube Cloud) analyses every push to `main`. See the [overview](https://sonarcloud.io/project/overview?id=BlueDotBrigade_weevil), and the workflow in `.github/workflows/sonarcube.yml`.

## How It Grades

- **Reliability and security:** the worst single finding sets the grade, however large the code is. One Blocker makes it E, and one Critical makes it D.
- **Maintainability:** a ratio of estimated rework to the size of the code.
- **The quality gate** judges only code changed since the last version. It fails on any new bug or weakness that isn't minor.

## The Goal

- Keep the quality gate green.
- Allow no Blocker or Critical finding anywhere in the project.
- Don't chase A grades for the whole project. Most of what's left is false positives, or "fixes" that would be wrong.

## The Rule Set

Keep **Sonar way comprehensive**. It finds more than the default rule set, at the cost of more triage.

Turn a rule off only when it is noise everywhere in Weevil, and list it here with the reason.

## A Finding That Won't Be Fixed

Decide case by case where to record it:

- **A decision about the code:** suppress it in the code, with the reason, so reviewers see it. For example, a cleanup that must not be cancelled:

  ```csharp
  #pragma warning disable S8949 // Deleting the extracted log must finish, so it takes no cancellation token.
  await Task.Run(extracted.Delete);
  #pragma warning restore S8949
  ```

- **A mistake by the analyser:** mark it **False positive** in SonarCloud, with a comment that says why. For example, XML namespace names flagged as insecure `http` addresses (#1364).

## Regular Expressions

Every regular expression gets a time limit, `RegularExpression.MatchTimeout`: 5 seconds per record (#1363). A filter that runs out of time stops and says why, and its results stay as they were.
