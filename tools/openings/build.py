"""Turns the opening list of https://github.com/lichess-org/chess-openings (CC0) into the table used by the game report.

usage: python build.py <folder with a.tsv ... e.tsv> <output.tsv>     (needs python-chess)
"""
import csv, io, sys
from pathlib import Path
import chess.pgn

positions = {}
for source in sorted(Path(sys.argv[1]).glob("[a-e].tsv")):
    with open(source, encoding="utf-8", newline="") as file:
        for row in csv.DictReader(file, delimiter="\t"):
            board = chess.pgn.read_game(io.StringIO(row["pgn"])).end().board()
            positions[f"{board.board_fen()} {'w' if board.turn else 'b'}"] = f"{row['eco']}\t{row['name']}"
Path(sys.argv[2]).write_text("".join(f"{k}\t{v}\n" for k, v in positions.items()), encoding="utf-8", newline="\n")
print(len(positions), "positions")
