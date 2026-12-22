; AttoLisp expression pretty-printing to LaTeX
; Exposes (print-expr expr) which converts a Lisp expression to LaTeX math notation

; Helper: get operator from a list expression
(define operator (expr)
  (if (list? expr)
      (car expr)
      nil))

; Helper: get first operand
(define first-operand (expr)
  (car (cdr expr)))

; Helper: get second operand
(define second-operand (expr)
  (car (cdr (cdr expr))))

; Helper: get all operands
(define operands (expr)
  (if (list? expr)
      (cdr expr)
      nil))

; Helper: join list of strings with separator
(define join-with (sep strings)
  (cond
    ((empty? strings) "")
    ((= (length strings) 1) (car strings))
    (else (concat (car strings) sep (join-with sep (cdr strings))))))

; Helper: map print-expr over a list
(define print-list (exprs)
  (if (empty? exprs)
      (list)
      (cons (print-expr (car exprs))
            (print-list (cdr exprs)))))

; Helper: operator precedence (higher = tighter binding)
(define precedence (op)
  (cond
    ((or (= op '+) (= op '-)) 1)
    ((or (= op '*) (= op '/)) 2)
    ((or (= op '^) (= op 'exp)) 3) ; exp prints as a power, e^{x}
    (else 4)))                     ; functions bring their own parentheses

; Helper: check if subexpression needs parentheses
(define needs-parens? (expr parent-op)
  (if (not (list? expr))
      nil
      (let ((expr-op (operator expr)))
        (and (not (= expr-op nil))
             (< (precedence expr-op) (precedence parent-op))))))

; Helper: print with conditional parentheses
(define print-with-parens (expr parent-op)
  (let ((printed (print-expr expr)))
    (if (needs-parens? expr parent-op)
        (concat "(" printed ")")
        printed)))

; Helper: like print-with-parens, but also parenthesizes equal precedence and
; negative numbers. Needed where dropping the parentheses changes the meaning:
; a - (b + c), -(a + b), (x^2)^3, (-2)^2
(define print-with-strict-parens (expr parent-op)
  (let ((printed (print-expr expr)))
    (if (if (list? expr)
            (<= (precedence (operator expr)) (precedence parent-op))
            (and (number? expr) (< expr 0)))
        (concat "(" printed ")")
        printed)))

; Print addition: a + b + c
(define print-sum (expr)
  (let ((terms (print-list (operands expr))))
    (join-with " + " terms)))

; Print subtraction: handle unary and binary
(define print-difference (expr)
  (let ((ops (operands expr)))
    (cond
      ; Unary: (- x) -> "-x"
      ((= (length ops) 1)
       (concat "-" (print-with-strict-parens (car ops) '-)))
      ; Binary: (- a b) -> "a - b"
      (else
       (concat (print-with-parens (first-operand expr) '-)
               " - "
               (print-with-strict-parens (second-operand expr) '-))))))

; Helper: does the printed text start with one of the given characters?
(define starts-with-any? (text chars)
  (and (> (str-length text) 0)
       (>= (index-of chars (substr text 0 1)) 0)))

; Helper: print a factor that follows another one; negative numbers get parentheses
(define print-later-factor (expr)
  (let ((printed (print-with-parens expr '*)))
    (if (starts-with-any? printed "-")
        (concat "(" printed ")")
        printed)))

; Helper: append the remaining factors to the text printed so far
(define print-factors (text previous factors)
  (if (empty? factors)
      text
      (let ((printed (print-later-factor (car factors))))
        (print-factors
          (if (and (number? previous)
                   (not (starts-with-any? printed "0123456789")))
              (concat text printed)              ; 2x
              (concat text " \\cdot " printed))  ; x \cdot y, 2 \cdot 3
          (car factors)
          (cdr factors)))))

; Print multiplication: a number directly before a non-number is written without \cdot
(define print-product (expr)
  (let ((factors (operands expr)))
    (if (empty? factors)
        "1"
        (print-factors (print-with-parens (car factors) '*)
                       (car factors)
                       (cdr factors)))))

; Print division: use \frac
(define print-fraction (expr)
  (concat "\\frac{"
          (print-expr (first-operand expr))
          "}{"
          (print-expr (second-operand expr))
          "}"))

; Print power: superscript
(define print-power (expr)
  (concat (print-with-strict-parens (first-operand expr) '^)
          "^{"
          (print-expr (second-operand expr))
          "}"))

; Print square root
(define print-sqrt (expr)
  (concat "\\sqrt{" (print-expr (first-operand expr)) "}"))

; Print exponential (e^x)
(define print-exp (expr)
  (concat "e^{" (print-expr (first-operand expr)) "}"))

; Print natural logarithm
(define print-log (expr)
  (concat "\\ln(" (print-expr (first-operand expr)) ")"))

; Print trigonometric function
(define print-trig (name expr)
  (concat "\\" name "(" (print-expr (first-operand expr)) ")"))

; Main print function
(define print-expr (expr)
  (cond
    ; Atoms: numbers and symbols
    ((not (list? expr))
     (concat "" expr))  ; concat auto-converts to string
    
    ; Arithmetic operators
    ((= (operator expr) '+) (print-sum expr))
    ((= (operator expr) '-) (print-difference expr))
    ((= (operator expr) '*) (print-product expr))
    ((= (operator expr) '/) (print-fraction expr))
    ((= (operator expr) '^) (print-power expr))
    
    ; Trigonometric functions
    ((= (operator expr) 'sin) (print-trig "sin" expr))
    ((= (operator expr) 'cos) (print-trig "cos" expr))
    ((= (operator expr) 'tan) (print-trig "tan" expr))
    
    ; Mathematical functions
    ((= (operator expr) 'sqrt) (print-sqrt expr))
    ((= (operator expr) 'exp) (print-exp expr))
    ((= (operator expr) 'log) (print-log expr))
    
    ; Unknown: generic function-style printing
    (else
     (concat (concat "" (operator expr))
             "("
             (join-with ", " (print-list (operands expr)))
             ")"))))

; Examples:
; (print-expr 'x)                => "x"
; (print-expr 42)                => "42"
; (print-expr '(+ x 2))          => "x + 2"
; (print-expr '(* 2 x))          => "2x"
; (print-expr '(/ x 2))          => "\frac{x}{2}"
; (print-expr '(sqrt x))         => "\sqrt{x}"
; (print-expr '(sin (* 2 x)))    => "\sin(2x)"
; (print-expr '(exp x))          => "e^{x}"
; (print-expr '(log x))          => "\ln(x)"
; (print-expr '(^ x 2))          => "x^{2}"
; (print-expr '(/ (+ x 1) (- x 1))) => "\frac{x + 1}{x - 1}"
; (print-expr '(* (+ a b) c))    => "(a + b) \cdot c"
