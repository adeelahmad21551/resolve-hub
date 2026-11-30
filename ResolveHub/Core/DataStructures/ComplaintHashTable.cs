using System;
using System.Collections.Generic;
using ResolveHub.Core.Models;

namespace ResolveHub.Core.DataStructures
{
    public class ComplaintHashTable
    {
        private class Node
        {
            public string    Key      { get; }
            public Complaint Value    { get; set; }
            public Node?     Next     { get; set; }

            public Node(string key, Complaint value)
            {
                Key   = key;
                Value = value;
            }
        }

        private readonly Node?[] _buckets;
        private readonly int     _capacity;
        private int              _count;

        public ComplaintHashTable(int capacity = 1_000)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _capacity = capacity;
            _buckets  = new Node[_capacity];
            _count    = 0;
        }

        public int Count => _count;

        public bool InsertOrMergeDuplicate(Complaint complaint)
        {
            if (complaint is null) throw new ArgumentNullException(nameof(complaint));

            string key    = complaint.CompositeKey;
            int    index  = GetBucketIndex(key);
            Node?  cursor = _buckets[index];

            while (cursor is not null)
            {
                if (cursor.Key == key)
                {

                    cursor.Value.DuplicateCount++;
                    cursor.Value.UpdatedAt = DateTime.UtcNow;
                    return false;
                }
                cursor = cursor.Next;
            }

            var newNode = new Node(key, complaint)
            {
                Next = _buckets[index]
            };
            _buckets[index] = newNode;
            _count++;
            return true;
        }

        public Complaint? Get(string compositeKey)
        {
            int   index  = GetBucketIndex(compositeKey);
            Node? cursor = _buckets[index];
            while (cursor is not null)
            {
                if (cursor.Key == compositeKey) return cursor.Value;
                cursor = cursor.Next;
            }
            return null;
        }

        public bool Contains(string compositeKey) => Get(compositeKey) is not null;

        public bool Remove(string compositeKey)
        {
            int   index  = GetBucketIndex(compositeKey);
            Node? cursor = _buckets[index];
            Node? prev   = null;

            while (cursor is not null)
            {
                if (cursor.Key == compositeKey)
                {
                    if (prev is null)
                        _buckets[index] = cursor.Next;
                    else
                        prev.Next = cursor.Next;

                    _count--;
                    return true;
                }
                prev   = cursor;
                cursor = cursor.Next;
            }
            return false;
        }
        public IEnumerable<Complaint> AllComplaints()
        {
            foreach (var head in _buckets)
            {
                Node? cursor = head;
                while (cursor is not null)
                {
                    yield return cursor.Value;
                    cursor = cursor.Next;
                }
            }
        }

        private int GetBucketIndex(string key)
        {

            return (key.GetHashCode() & 0x7FFFFFFF) % _capacity;
        }
    }
}
