#!/usr/bin/env bash
set -euo pipefail

repo_root="$(git rev-parse --show-toplevel)"
paper_dir="${repo_root}/docs/papers"
paper="llm-chess-arena.tex"

command -v pdflatex >/dev/null 2>&1 || {
  echo "pdflatex is required. Install a TeX Live distribution, then rerun $0." >&2
  exit 2
}

node "${repo_root}/scripts/check-papers.mjs"

cd "${paper_dir}"
pdflatex -interaction=nonstopmode -halt-on-error "${paper}"
pdflatex -interaction=nonstopmode -halt-on-error "${paper}"

echo "Built ${paper_dir}/llm-chess-arena.pdf"
