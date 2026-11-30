# SonarCloud

> Decided by the owner on 2026-11-29 (#1370). The goal was raised to Medium on 2026-11-30 (#1397).

SonarCloud (SonarQube Cloud) analyses every push to `main` and `Releases/3.x`, and runs on demand. It doesn't analyse pull requests, so check its result after each merge. See the [overview](https://sonarcloud.io/project/overview?id=BlueDotBrigade_weevil), and the workflow in `.github/workflows/sonarcube.yml`.

## How It Grades

- **Reliability and security:** the worst single finding sets the grade, however large the code is. One Blocker makes it E, one High D, one Medium C, and one Low B.
- **Maintainability:** a ratio of estimated rework to the size of the code.
- **The quality gate** judges only code changed since the last version. Its conditions are set in SonarCloud: see the project's quality gate there.

## The Goal

- Make the quality gate green, and keep it green.
- Allow no reliability or security issue of Medium severity or higher (Blocker, High or Medium) anywhere in the project. Code smells, such as methods SonarCloud finds too complex, aren't part of this goal. SonarCloud's list of these issues should be empty, on [`main`](https://sonarcloud.io/project/issues?id=BlueDotBrigade_weevil&impactSeverities=BLOCKER%2CHIGH%2CMEDIUM&impactSoftwareQualities=SECURITY%2CRELIABILITY&issueStatuses=OPEN%2CCONFIRMED) and on [`Releases/3.x`](https://sonarcloud.io/project/issues?id=BlueDotBrigade_weevil&impactSeverities=BLOCKER%2CHIGH%2CMEDIUM&impactSoftwareQualities=SECURITY%2CRELIABILITY&issueStatuses=OPEN%2CCONFIRMED&branch=Releases%2F3.x).
- Don't chase A grades for the whole project.

## The Rule Set

Keep **Sonar way comprehensive**. It finds more than the default rule set, at the cost of more triage.

## A Finding That Won't Be Fixed

Record the decision where reviewers see it, and cite a GitHub issue that explains why:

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
