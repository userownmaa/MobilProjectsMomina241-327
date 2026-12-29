# Собрать задание и пояснительную записку командой make
PDFLATEX = pdflatex -interaction=nonstopmode -halt-on-error -file-line-error

.PHONY: all task paper
all: paper

paper: task
	$(PDFLATEX) paper.tex
	bibtex paper
	$(PDFLATEX) paper.tex
	$(PDFLATEX) paper.tex

task:
	$(PDFLATEX) task.tex
	$(PDFLATEX) task.tex

