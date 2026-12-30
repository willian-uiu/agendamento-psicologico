import * as React from "react";
import { cn } from "@/lib/cn";

export type BadgeVariant = "default" | "brand" | "sage" | "amber" | "danger" | "outline";

const styles: Record<BadgeVariant, string> = {
  default: "bg-surface-subtle text-ink-secondary border border-line",
  brand: "bg-brand-soft text-ink border border-line",
  sage: "bg-sage-soft text-sage-text border border-sage-border",
  amber: "bg-amber-soft text-amber-text border border-amber-border",
  danger: "bg-danger-soft text-danger-text border border-danger-border",
  outline: "bg-transparent text-ink-secondary border border-line-strong/70",
};

export interface BadgeProps extends React.HTMLAttributes<HTMLSpanElement> {
  variant?: BadgeVariant;
}

export function Badge({ className, variant = "default", ...props }: BadgeProps) {
  return (
    <span
      className={cn(
        "inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 text-xs font-semibold leading-5",
        styles[variant],
        className
      )}
      {...props}
    />
  );
}
