import { useDebouncedValue } from "@mantine/hooks";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { AxiosError } from "axios";
import { recurringRulePreviewQueryKey } from "~/helpers/requests";
import {
  IRecurringRulePreviewRequest,
  IRecurringRulePreviewResponse,
} from "~/models/recurringRule";
import { useAuth } from "~/providers/AuthProvider/AuthProvider";

const PREVIEW_DELAY_MS = 400;

/** Previews a rule once the user pauses. A null rule is incomplete and is not requested. */
export const useRecurringRulePreviewQuery = (
  rule: IRecurringRulePreviewRequest | null,
) => {
  const { request } = useAuth();
  // Debouncing the text, unlike the object, does not restart on every render.
  const currentRule = rule ? JSON.stringify(rule) : null;
  const [serializedRule] = useDebouncedValue(currentRule, PREVIEW_DELAY_MS);

  const { data, error, isPlaceholderData } = useQuery<
    IRecurringRulePreviewResponse,
    AxiosError
  >({
    queryKey: [recurringRulePreviewQueryKey, serializedRule],
    queryFn: async () => {
      const response = await request({
        url: "/api/recurringRule/preview",
        method: "POST",
        data: JSON.parse(serializedRule!),
      });

      return response.data as IRecurringRulePreviewResponse;
    },
    enabled: rule !== null && serializedRule !== null,
    placeholderData: keepPreviousData,
    retry: false,
  });

  return {
    data,
    error,
    /** Whether the result is for an earlier version of the rule, and must not be shown. */
    isOutdated: currentRule !== serializedRule || isPlaceholderData,
  };
};
