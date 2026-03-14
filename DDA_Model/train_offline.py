"""Offline training entry point.

Next step:
- Load JSONL logs.
- Build state/action/reward tuples.
- Train a lightweight model (tabular Q-learning or small regressor).
- Export policy for Unity-side inference.
"""


def main() -> None:
    print("Offline training scaffold is ready.")


if __name__ == "__main__":
    main()
