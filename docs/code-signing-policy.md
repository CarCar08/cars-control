# Code signing policy

C.A.R.S. Control's installer is being prepared for free code signing from the [SignPath Foundation](https://signpath.org), using [SignPath.io](https://signpath.io). Until the first signed release, installers are unsigned and Windows SmartScreen asks once; every release publishes a `SHA256SUMS.txt` you can check (see [the install guide](install.md#windows-protected-your-pc-smartscreen)).

Once signing is active, this is the policy:

- **Source and build:** releases are built from the public source by the project's GitHub Actions workflow, which runs the tests and an update test first.
- **Committers and reviewers:** the repository owner, [CarCar08](https://github.com/CarCar08).
- **Approvers:** the repository owner approves every signing request, one release at a time.
- **Publisher shown by Windows:** SignPath Foundation (the certificate belongs to the Foundation, which signs only projects that meet its open-source conditions).
- **Privacy:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. [docs/security.md](security.md#7-what-it-connects-to) lists every connection the app can make and what it stores.
