# Synopsis Structure

Use this structure as a starting point and adapt it to your topic. Keep the synopsis within 2–3 pages and connect the practical work to theory throughout.

## 1. Introduction / Motivation

Introduce the practical problem and explain why it is interesting. Give only the background needed to understand the integration challenge and your chosen scope.

## 2. Problem statement

Write a precise question in approximately 2–10 lines. Make it possible to analyse and evaluate your solution, including its advantages, disadvantages and relationship to course theory.

### Example of a focused question

> How can a transactional outbox and an idempotent consumer prevent lost orders and duplicate reservations when a service crashes between saving an order and publishing its event?

Define the failure cases you will investigate and what is outside the scope.

## 3. Methodology

Explain how you will investigate the question. Refer to relevant course material and other sources, and justify your method.

- What small system or workflow will you implement?
- Which alternatives will you compare, and why?
- What will you test or measure, and under which conditions?
- What evidence would support or challenge your hypothesis?

## 4. Analysis & Results

Explain what you implemented, why you made the key choices, and what you found. A small architecture or sequence diagram can show service boundaries, communication and ownership of data.

Present the tests, measurements or failure scenarios that answer your question. Connect the results to theory and discuss trade-offs, assumptions and limitations.

Include only code excerpts that help explain an important choice or result. Keep the full implementation in the repository. Build only enough surrounding functionality to support the investigation.

## 5. Conclusion

Answer the problem statement using your findings. State whether the evidence supports your hypothesis and what remains uncertain. Summarise the most important trade-offs without introducing new results.

## References and appendix

List the sources used and reference them in the text. Link to your repository and explain how to run the relevant example or tests. Put supporting figures, tables or longer output in an appendix when useful; keep the main argument understandable without it.

## Before handing in

- Do the theory, implementation, evaluation and conclusion address the same question?
- Can you explain the design choices and the limitations of the evidence?
- Is the text within the page limit?
- If you worked in a group, does the Git history show contributions from every member?
