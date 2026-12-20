# sdo-launcher

- Checkout the [documentation](https://naz-hage.github.io/sdo-launcher/) for more information.

## Prerequisites

- .NET 10.0 or later

## Distribution
- This class library is released to nuget.org as `sdo-launcher` package.

## Usage
- Check out the [README](./launcher/README.md) file for usage examples.
- `StepExecutor` supports selecting a step by its unique name or by one or more
  zero-based indices. Multiple selected steps run sequentially in the order
  requested; the existing single-index API remains supported.
- Named `stages` group existing steps and execute them sequentially with one
  call.
- `LockStart` and `LockVerifyStart` resolve supported Windows desktop app
  execution aliases to their current executable. They hold the alias open
  without delete sharing, lock the executable, and launch the locked target
  directly. `LockVerifyStart` also verifies the target's signature. Unsupported
  alias formats fail rather than bypass these checks.

## License
- This project is licensed under the MIT License - see the [LICENSE](./LICENSE) file for details.

## Contributing
- We'd love to see your contributions to this project! Please feel free to fork the repo, write issues, or send en email to nhage@comcast.net.
- This project is open to contributions from the community. We welcome any bug fixes, improvements, or new features.