; AttoLisp standard library (.al)
; Commonly used functions: abs, map, filter, reduce, range, compose
; Note: For string length use built-in (str-length s)

; Absolute value
(define abs (x)
  (if (< x 0)
      (- x)
      x))

; The list functions below use accumulators so that every loop is a tail call
; and long lists do not exhaust the stack. empty? and length are built-ins.

; Map higher-order function
(define map (f xs)
  (letrec ((loop (lambda (ys acc)
             (if (empty? ys)
                 (reverse acc)
                 (loop (cdr ys) (cons (f (car ys)) acc))))))
    (loop xs (list))))

; Filter higher-order function
(define filter (pred xs)
  (letrec ((loop (lambda (ys acc)
             (if (empty? ys)
                 (reverse acc)
                 (loop (cdr ys)
                       (if (pred (car ys)) (cons (car ys) acc) acc))))))
    (loop xs (list))))

; Reduce/fold-left
(define reduce (f acc xs)
  (if (empty? xs)
      acc
      (reduce f (f acc (car xs)) (cdr xs))))

; Create a list of integers from start to end inclusive
(define range (start end)
  (letrec ((loop (lambda (i acc)
             (if (> i end)
                 (reverse acc)
                 (loop (+ i 1) (cons i acc))))))
    (loop start (list))))

; Function composition
(define compose (f g)
  (lambda (x)
    (f (g x))))

; Boolean ops are provided by built-ins: and, or, not, xor

; Reverse a list
(define reverse (xs)
  (letrec ((loop (lambda (acc ys)
             (if (empty? ys)
                 acc
                 (loop (cons (car ys) acc) (cdr ys))))))
    (loop (list) xs)))

; Merge/append two lists
(define merge (a b)
  (letrec ((loop (lambda (ys acc)
             (if (empty? ys)
                 acc
                 (loop (cdr ys) (cons (car ys) acc))))))
    (loop (reverse a) b)))

; Standard aliases for list head and tail
(define first (xs)
  (car xs))

(define tail (xs)
  (cdr xs))

; Alias 'head' for 'car'
(define head (xs)
  (car xs))

; Examples:
; (abs -5)                ; => 5
; (length (list 1 2 3))   ; => 3
; (map (lambda (x) (* x 2)) (list 1 2 3))   ; => (2 4 6)
; (filter (lambda (x) (> x 1)) (list 1 2 3)) ; => (2 3)
; (reduce (lambda (acc x) (+ acc x)) 0 (list 1 2 3)) ; => 6
; (range 3 6)            ; => (3 4 5 6)
; ((compose (lambda (x) (+ x 1)) (lambda (x) (* x 2))) 5) ; => 11
; (xor true false)      ; => true
; (xor true true)       ; => false
; (xor false false)     ; => false
