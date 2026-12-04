using UnityEngine;
using UnityEngine.AI;
using System.Collections;

[RequireComponent(typeof(NavMeshAgent))]
public class OstrichNavigation : MonoBehaviour
{
    [Header("Destinations")]

    [Tooltip("The location of the ostrich nest.")]
    [SerializeField] private Transform nestPoint;

    [Tooltip("Possible destinations the ostrich can randomly walk to.")]
    [SerializeField] private Transform[] awayPoints;

    [Header("Settings")]

    [Tooltip("How long the ostrich waits at the nest in seconds.")]
    [SerializeField] private float nestWaitTime = 5f;

    [Tooltip("How long the ostrich waits at an away point in seconds.")]
    [SerializeField] private float awayWaitTime = 5f;

    private NavMeshAgent agent;

    private void Start()
    {
        agent = GetComponent<NavMeshAgent>();

        if (nestPoint == null || awayPoints == null || awayPoints.Length == 0)
        {
            Debug.LogWarning("Please assign a nest point and at least one away point.");
            return;
        }

        foreach (Transform point in awayPoints)
        {
            if (point == null)
            {
                Debug.LogWarning("An away point has not been assigned.");
                return;
            }
        }

        StartCoroutine(MovementLoop());
    }

    private IEnumerator MovementLoop()
    {
        while (true)
        {
            // Walk towards the eggs
            agent.SetDestination(nestPoint.position);

            yield return StartCoroutine(WaitForArrival());

            // Wait near the eggs
            yield return new WaitForSeconds(nestWaitTime);

            // Randomly select an away point
            int randomIndex = Random.Range(0, awayPoints.Length);
            Transform selectedAwayPoint = awayPoints[randomIndex];

            // Walk towards the selected away point
            agent.SetDestination(selectedAwayPoint.position);

            yield return StartCoroutine(WaitForArrival());

            // Wait away from the eggs
            yield return new WaitForSeconds(awayWaitTime);
        }
    }

    private IEnumerator WaitForArrival()
    {
        yield return null;

        yield return new WaitUntil(() =>
            !agent.pathPending &&
            agent.remainingDistance <= agent.stoppingDistance &&
            (!agent.hasPath || agent.velocity.sqrMagnitude < 0.01f)
        );
    }
}
