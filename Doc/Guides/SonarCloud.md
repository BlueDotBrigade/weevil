# SonarCloud

> Decided by the owner on 2026-11-29 (#1370).

SonarCloud (SonarQube Cloud) analyses every push to `main` and `Releases/3.x`, and runs on demand. It doesn't analyse pull requests, so check its result after each merge. See the [overview](https://sonarcloud.io/project/overview?id=BlueDotBrigade_weevil), and the workflow in `.github/workflows/sonarcube.yml`.

## How It Grades

- **Reliability and security:** the worst single finding sets the grade, however large the code is. One Blocker makes it E, one Critical D, one Major C, and one Minor B.
- **Maintainability:** a ratio of estimated rework to the size of the code.
- **The quality gate** judges only code changed since the last version. Its conditions are set in SonarCloud: see the project's quality gate there.

## The Goal

- Make the quality gate green, and keep it green.
- Allow no Blocker or Critical bug or weakness anywhere in the project. Code smells, such as methods SonarCloud finds too complex, aren't part of this goal.
- Don't chase A grades for the whole project.

## The Rule Set

Keep **Sonar way comprehensive**. It finds more than the default rule set, at the cost of more triage.

## A Finding That Won't Be Fixed

Record the decision in the code, where reviewers see it, and in a GitHub issue that explains why:

1. **Say it in C#, where C# can.** For example, a call that is deliberately not cancellable passes `CancellationToken.None`, with a one-line reason (#1375):

   ```csharp
   // Not cancellable: a cleanup must run (#1375).
   await Task.Run(extracted.Delete, CancellationToken.None);
   ```

2. **Otherwise, suppress it with a pragma** around the line SonarCloud reports, with a short comment that cites the issue:

   ```csharp
   #pragma warning disable S4158 // A false positive: StartNewRun fills activeRuns (#1370).
   if (activeRuns.TryGetValue(currentState.Key, out ValueRun? existingRun))
   #pragma warning restore S4158
   ```

3. **In a file that isn't C#,** such as a script, mark the finding **False positive** in SonarCloud, with a comment that cites the issue.

## Regular Expressions

Every regular expression gets a time limit (#1363). See [Filtering.md](../Design/Filtering.md) for the limit, and what a filter does when it runs out of time.
